using System.Globalization;
using System.Text;
using System.Text.Json;
using Aw.Evidence.Core;
using Aw.Evidence.Core.Files;
using Aw.Evidence.Core.Guard;
using Aw.Evidence.Core.Ios;
using Aw.Evidence.Core.Publishing;
using Aw.Evidence.Core.Runs;
using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Evidence.Features.GhPublish;

/// <summary>
/// Reads the run, verifies every image was reviewed, commits the images to the PR's evidence branch through gh, and writes pr-comment.md.
/// </summary>
internal sealed class GhPublishService(IRunFiles files, IGhRunner gh, JsonSerializerOptions json) : IService<GhPublishRequest, GhPublishResponse>
{
    public async ValueTask<Result<GhPublishResponse>> Handle(GhPublishRequest request, CancellationToken cancellationToken)
    {
        var run = await ReadRunAsync(request, cancellationToken).ConfigureAwait(false);
        if (run.IsError)
        {
            return run.Error;
        }

        var (provenance, images, comment) = run.Value;

        var contents = new List<(string Local, byte[] Content)>();
        foreach (var image in images)
        {
            var read = await files.ReadAsync(image, cancellationToken).ConfigureAwait(false);
            if (read.IsError)
            {
                return read.Error;
            }

            contents.Add((image, read.Value));
        }

        if (contents.Count == 0)
        {
            return EvidenceErrors.Invalid.With("the run has no images to publish");
        }

        string[] unreviewed = [.. images.Where(i => !request.Reviewed.Contains(i, StringComparer.Ordinal))];
        if (unreviewed.Length > 0)
        {
            return new GhPublishResponse(provenance, ReviewBlocked: true, unreviewed, Branch: null, Commit: null, new Dictionary<string, string>(StringComparer.Ordinal), CommentFile: null, []);
        }

        return await PushAsync(request, provenance, contents, comment, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<GhPublishResponse>> PushAsync(
        GhPublishRequest request, Provenance provenance, List<(string Local, byte[] Content)> contents, Func<IReadOnlyDictionary<string, string>, string> comment, CancellationToken cancellationToken)
    {
        var runId = RunPath.NameOf(request.RunDirectory);
        var branch = $"ui-evidence/pr-{request.Pr.ToString(CultureInfo.InvariantCulture)}";
        var prefix = $"pr-{request.Pr.ToString(CultureInfo.InvariantCulture)}/{runId}";
        var repoPaths = contents.Select(c => (c.Local, Path: $"{prefix}/{RunPath.NameOf(c.Local)}", c.Content)).ToList();

        var committed = await new EvidenceBranch(gh, request.Repo)
            .CommitAsync(branch, [.. repoPaths.Select(static p => (p.Path, p.Content))], $"ui-evidence: PR #{request.Pr.ToString(CultureInfo.InvariantCulture)} run {runId}", cancellationToken)
            .ConfigureAwait(false);
        if (committed.IsError)
        {
            return committed.Error;
        }

        var commit = committed.Value;
        var urls = repoPaths.ToDictionary(p => p.Local, p => $"https://github.com/{request.Repo}/blob/{commit}/{p.Path}?raw=true", StringComparer.Ordinal);
        var commentFile = RunPath.Combine(request.RunDirectory, "pr-comment.md");
        var written = await files.WriteAsync(commentFile, Encoding.UTF8.GetBytes(comment(urls)), cancellationToken).ConfigureAwait(false);
        if (written.IsError)
        {
            return written.Error;
        }

        string[] post = ["gh", "pr", "comment", request.Pr.ToString(CultureInfo.InvariantCulture), "--repo", request.Repo, "--body-file", commentFile];
        return new GhPublishResponse(provenance, ReviewBlocked: false, [], branch, commit, urls, commentFile, post);
    }

    // The run's provenance, its images in order (each once), and the comment that embeds them.
    private async ValueTask<Result<(Provenance Provenance, string[] Images, Func<IReadOnlyDictionary<string, string>, string> Comment)>> ReadRunAsync(
        GhPublishRequest request, CancellationToken cancellationToken)
    {
        var parity = await files.ReadAsync(RunPath.Combine(request.RunDirectory, ParitySummary.FileName), cancellationToken).ConfigureAwait(false);
        if (parity.IsSuccess)
        {
            return RunFileReader.Parity(parity.Value, json).Map(static s => (
                s.Provenance,
                s.Frames.Select(static f => f.Files.SideBySide).Distinct(StringComparer.Ordinal).ToArray(),
                (Func<IReadOnlyDictionary<string, string>, string>)(urls => Embed(ParityComments.GitHub(s), urls))));
        }

        if (parity.Error.Code != EvidenceErrors.FileNotFound.Code)
        {
            return parity.Error;
        }

        var script = await files.ReadAsync(RunPath.Combine(request.RunDirectory, RunSummary.FileName), cancellationToken).ConfigureAwait(false);
        var phone = script.Bind(b => IosSummaryReader.Read(b, json));
        if (phone is { IsSuccess: true, Value: { } ios })
        {
            // the fixtures are made up, so a phone run holds no one's data; a frame that was never taken has no picture
            return (
                ProvenanceRules.For(HostKind.Local, request.Provenance),
                [.. ios.Frames.Where(static f => f.Problem is null).Select(static f => f.Files.Frame)],
                urls => IosComment.Render(
                    ios,
                    path => urls.TryGetValue(path, out var url) ? $"<img src=\"{url}\" width=\"360\" alt=\"{RunPath.NameOf(path)}\">" : path));
        }

        return script.Bind(b => RunFileReader.Summary(b, json)).Map(s => (
            ClaimedProvenance(s, request.Provenance),
            s.Steps.Select(static x => x.Screenshot).Distinct(StringComparer.Ordinal).ToArray(),
            (Func<IReadOnlyDictionary<string, string>, string>)(urls => Embed(EvidenceComment.Render(s, note: null, urls), urls))));
    }

    // A local run is seeded only on the caller's word; a run on any other host passed the host guard, so it ran on a
    // preview (a scrubbed extract) unless the caller said unknown.
    private static Provenance ClaimedProvenance(RunSummary summary, DbProvenance? claimed) =>
        ProvenanceRules.For(HostGuard.IsLocal(summary.Host) ? HostKind.Local : HostKind.Preview, claimed);

    private static string Embed(string body, IReadOnlyDictionary<string, string> urls) =>
        string.Join('\n', [body, string.Empty, .. urls.Select(static u => $"![{RunPath.NameOf(u.Key)}]({u.Value})")]) + "\n";
}

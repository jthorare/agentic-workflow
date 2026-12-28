using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Checks;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Workflow.Engine.Runtime;

namespace Aw.Sindri.Features.Scrub;

/// <summary>
/// The scan of 'scrub --pushed' (issue 5377): each commit the remote does not have, its added lines and its message (issue 6266), on its own, because a secret added in one commit and removed in the next still reaches the remote. It fails closed: a commit
/// it can't list or read in full is SND-SCRUB-008, never a pass.
/// </summary>
/// <param name="commits">The commits the remote does not have.</param>
/// <param name="diff">The lines a commit added.</param>
/// <param name="finder">Names the rule and value of each secret on a line.</param>
/// <param name="scrubber">Takes a secret out of a file name.</param>
internal sealed class PushedScan(IOutgoingCommits commits, IDiffContent diff, ISecretFinder finder, ITextScrubber scrubber) : IPushScan
{
    // Git knows the empty tree in every repository, so a root commit's whole content counts as added.
    private const string EmptyTreeSha1 = "4b825dc642cb6eb9a060e54bf8d69288fbee4904";
    private const string EmptyTreeSha256 = "6ef19b41225c5369f1c104d45d8d85efa9b057b53b14b4b9b939dd74decc5321";

    // why 'origin': Sindri's own push goes to the URL of the checkout's origin, so only what origin's branches hold is known to be there
    private const string OwnRemote = "origin";

    // The place a finding in a commit's message names, where a finding in a file names the file.
    private const string MessagePath = "commit message";

    public async ValueTask<Result<Unit>> Outgoing(string checkout, string sha, string? remoteSha, CancellationToken cancellationToken)
    {
        var scanned = await Run(checkout, [remoteSha is null ? sha : $"{sha}:{remoteSha}"], OwnRemote, cancellationToken).ConfigureAwait(false);
        return scanned.IsError ? scanned.Error : Unit.Value;
    }

    internal async ValueTask<Result<ScrubResponse>> Run(string? repo, IReadOnlyList<string> pushed, string? remote, CancellationToken cancellationToken)
    {
        var folder = repo ?? ".";
        var outgoing = await Outgoing(folder, pushed, remote, cancellationToken).ConfigureAwait(false);
        if (outgoing.IsError)
        {
            return outgoing.Error;
        }

        List<string> found = [];
        foreach (var commit in outgoing.Value)
        {
            var added = await Published(folder, commit, cancellationToken).ConfigureAwait(false);
            if (added.IsError)
            {
                return SindriErrors.ScrubPushUnreadable.With($"commit {Short(commit)} can't be scanned: {scrubber.Scrub(added.Error.Message)}");
            }

            found.AddRange(SecretScan.Findings(SindriErrors.ScrubPushedSecrets.Code, added.Value, finder)
                .Select(f => string.Create(CultureInfo.InvariantCulture, $"{Short(commit)} {scrubber.Scrub(f.Path ?? string.Empty)}:{f.Line}")));
        }

        return found.Count == 0
            ? new ScrubResponse("No secrets in the pushed commits.\n")
            : SindriErrors.ScrubPushedSecrets.With($"refused: {found.Count} likely secret(s) in the commits this push would send. Take each one out of the commit's history (rewrite the commit that added it: a later commit that deletes it still sends it) and rotate it:\n{string.Join('\n', found)}");
    }

    // The commits of every pushed ref, each once.
    private async ValueTask<Result<IReadOnlyList<OutgoingCommit>>> Outgoing(string folder, IReadOnlyList<string> pushed, string? remote, CancellationToken cancellationToken)
    {
        Dictionary<string, OutgoingCommit> all = new(StringComparer.Ordinal);
        foreach (var text in pushed)
        {
            if (PushedRef.Parse(text) is not { } reference)
            {
                return SindriErrors.ScrubPushUnreadable.With("a pushed ref is not <sha> or <sha>:<remote sha> with full commit ids");
            }

            var missing = await commits.NotOnRemote(folder, reference.Sha, reference.RemoteSha, remote, cancellationToken).ConfigureAwait(false);
            if (missing.IsError)
            {
                return missing.Error;
            }

            foreach (var commit in missing.Value)
            {
                _ = all.TryAdd(commit.Sha, commit);
            }
        }

        return Results.Success<IReadOnlyList<OutgoingCommit>>([.. all.Values]);
    }

    // What a push publishes of one commit: the lines it added, and its message.
    private async ValueTask<Result<IReadOnlyList<AddedLine>>> Published(string folder, OutgoingCommit commit, CancellationToken cancellationToken)
    {
        var added = await OwnLines(folder, commit, cancellationToken).ConfigureAwait(false);
        if (added.IsError)
        {
            return added.Error;
        }

        var message = await commits.Message(folder, commit.Sha, cancellationToken).ConfigureAwait(false);
        if (message.IsError)
        {
            return message.Error;
        }

        IReadOnlyList<AddedLine> all = [.. added.Value, .. message.Value.Split('\n').Select(static (text, at) => new AddedLine(MessagePath, at + 1, text.TrimEnd('\r')))];
        return Results.Success(all);
    }

    // The lines that are new against every parent: what a merge brings in from a parent belongs to that parent's commits, which are scanned themselves or are on the remote already.
    private async ValueTask<Result<IReadOnlyList<AddedLine>>> OwnLines(string folder, OutgoingCommit commit, CancellationToken cancellationToken)
    {
        var against = commit.Parents.Count == 0 ? [commit.Sha.Length == EmptyTreeSha256.Length ? EmptyTreeSha256 : EmptyTreeSha1] : commit.Parents;
        IReadOnlyList<AddedLine>? own = null;
        foreach (var parent in against)
        {
            var added = await diff.AddedLines(folder, parent, commit.Sha, cancellationToken).ConfigureAwait(false);
            if (added.IsError)
            {
                return added.Error;
            }

            var places = added.Value.Select(static l => (l.Path, l.Line)).ToHashSet();
            own = own is null
                ? [.. added.Value.Select(static l => new AddedLine(l.Path, l.Line, l.Text))]
                : [.. own.Where(l => places.Contains((l.Path, l.Line)))];
        }

        return own is null
            ? Results.Success<IReadOnlyList<AddedLine>>([])
            : await MarkBinary(folder, against[0], commit.Sha, own, cancellationToken).ConfigureAwait(false);
    }

    // Marks the lines of the files git calls binary against the first parent, as the staged scan does: SecretScan runs only the fixed-prefix rules on such a file when it also holds a NUL byte.
    private async ValueTask<Result<IReadOnlyList<AddedLine>>> MarkBinary(string folder, string parent, string sha, IReadOnlyList<AddedLine> lines, CancellationToken cancellationToken)
    {
        if (!lines.Any(static l => l.Text.Contains('\0', StringComparison.Ordinal)))
        {
            return Results.Success(lines);
        }

        var binary = await diff.BinaryPaths(folder, parent, sha, cancellationToken).ConfigureAwait(false);
        return binary.IsError
            ? binary.Error
            : Results.Success<IReadOnlyList<AddedLine>>([.. lines.Select(l => binary.Value.Contains(l.Path) ? l with { InBinaryFile = true } : l)]);
    }

    private static string Short(OutgoingCommit commit) => commit.Sha[..12];
}

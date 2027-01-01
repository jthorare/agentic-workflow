using System.Globalization;
using Aw.Context.Core.Audience;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Sync;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Which PRs Context's stored records say closed or merged, read as the owner would see them (<c language="text">IContextEngine.StoredPulls</c> with the human's audiences). A PR
/// counts as closed only on a stored record in state Closed or Merged. No record is "not known": a PR opened since the last sync, an open PR older than the index window (never
/// stored) and a PR of a repo with no profile repo (the feed drops it) all stay out of the answer. The whole read is null, closing nothing, unless the profile has a GitHub source
/// naming repos that is usable, has a full read done and did not fail its last pull: a failing source holds records that may be stale (a PR reopened since).
/// </summary>
/// <param name="approvals">The profile: the repos and the context settings.</param>
/// <param name="engine">Context's facade: the settings check, the GitHub source's state and the stored PR records.</param>
[AwService(AwServiceLifetime.Scoped, typeof(IOpenPrHeads))]
[AwService(AwServiceLifetime.Scoped, typeof(IOpenPrIndex))]
internal sealed class ContextOpenPrIndex(IApprovedProfile approvals, IContextEngine engine) : IOpenPrIndex, IOpenPrHeads
{
    private const string GithubSource = "github";
    private const string PullKeyPrefix = "github:pr/";

    public async ValueTask<Result<IReadOnlyDictionary<string, ClosedPull>?>> Closed(IReadOnlyList<string> prs, CancellationToken cancellationToken)
    {
        var source = await Trusted(cancellationToken).ConfigureAwait(false);
        if (source.IsError || source.Value is not { } github)
        {
            return source.IsError ? source.Error : Results.Success<IReadOnlyDictionary<string, ClosedPull>?>(value: null);
        }

        return await Stored(github, Keys(prs, github.Repos), cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<Result<IReadOnlyList<OpenPrHead>?>> Open(CancellationToken cancellationToken)
    {
        var source = await Trusted(cancellationToken).ConfigureAwait(false);
        if (source.IsError || source.Value is not { } github)
        {
            return source.IsError ? source.Error : Results.Success<IReadOnlyList<OpenPrHead>?>(value: null);
        }

        var records = await engine.OpenPulls(github.Audience, cancellationToken).ConfigureAwait(false);
        if (records.IsError)
        {
            return records.Error;
        }

        var listed = github.Repos.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var open = new List<OpenPrHead>();
        foreach (var record in records.Value)
        {
            if (BoardPr.TryParse(Name(record.Key.Value), out var repo, out var number) && listed.Contains(repo))
            {
                open.Add(new OpenPrHead(repo, number, record.Pull?.HeadRepo, record.Pull?.HeadRef));
            }
        }

        return open;
    }

    // the GitHub source when it can be trusted, else null: the settings' repos and the human's audiences (what the PR review page reads with)
    private async ValueTask<Result<GitHubRead?>> Trusted(CancellationToken cancellationToken)
    {
        var approved = await approvals.ForRead(cancellationToken).ConfigureAwait(false);
        if (approved.IsError || approved.Value is not { } loaded)
        {
            return approved.IsError ? approved.Error : Untrusted();
        }

        ProfileRepoEntry[] entries = [.. (loaded.Profile.Repos ?? []).Select(static r => new ProfileRepoEntry(r.Name, r.Path))];
        var settings = engine.CheckSettings(loaded.Profile.Context, entries);
        if (settings.IsError || settings.Value.GitHub is not { Repos: { Count: > 0 } repos })
        {
            return Untrusted();   // why: a context section that doesn't check is the profile's problem, shown by doctor; the sweep only waits
        }

        var scope = new ContextScope(loaded.Profile.Context, ScopeRules.Usable(entries), new ContextCaller(ContextCallerKind.Service, Repo: null, ContextClient.Service));
        var progress = await engine.Progress(scope, cancellationToken).ConfigureAwait(false);
        if (progress.IsError)
        {
            return progress.Error;
        }

        return Working(progress.Value) ? await Audience(settings.Value, scope, repos, cancellationToken).ConfigureAwait(false) : Untrusted();
    }

    private static async ValueTask<Result<GitHubRead?>> Audience(ContextSettings settings, ContextScope scope, IReadOnlyList<string> repos, CancellationToken cancellationToken)
    {
        var allowed = await RecordMask.Allowed(settings, scope.Repos, ContextCallerKind.Human, cancellationToken).ConfigureAwait(false);
        return allowed.IsError ? allowed.Error : new GitHubRead(repos, new AudienceScope(allowed.Value));
    }

    private static Result<GitHubRead?> Untrusted() => Results.Success<GitHubRead?>(value: null);

    // why: a failed pull commits nothing, so the phase (Usable, Complete) stays where the last good pull left it; only the failure count and the last error say the source is down
    private static bool Working(IReadOnlyList<SourceProgress> sources) =>
        sources.FirstOrDefault(static p => p.Source.Value == GithubSource) is { Usable: true, Complete: true, LastError: null } github && github.Failures is not > 0;

    // The record keys of the PRs whose repo the GitHub source lists, spelled as the profile lists the repo (the stored key's spelling).
    private static List<RecordKey> Keys(IReadOnlyList<string> prs, IReadOnlyList<string> repos)
    {
        var listed = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var repo in repos)
        {
            _ = listed.TryAdd(repo.ToLowerInvariant(), repo);
        }

        var keys = new List<RecordKey>();
        foreach (var pr in prs)
        {
            if (BoardPr.TryParse(pr, out var repo, out var number) && listed.TryGetValue(repo, out var spelled))
            {
                keys.Add(RecordKey.From(string.Create(CultureInfo.InvariantCulture, $"{PullKeyPrefix}{spelled}/{number}")));
            }
        }

        return keys;
    }

    private async ValueTask<Result<IReadOnlyDictionary<string, ClosedPull>?>> Stored(GitHubRead github, List<RecordKey> keys, CancellationToken cancellationToken)
    {
        var records = await engine.StoredPulls(keys, github.Audience, cancellationToken).ConfigureAwait(false);
        if (records.IsError)
        {
            return records.Error;
        }

        var closed = new Dictionary<string, ClosedPull>(StringComparer.Ordinal);
        foreach (var record in records.Value)
        {
            if (record.State is RecordState.Closed or RecordState.Merged && Name(record.Key.Value) is { } name)
            {
                var merged = record.State is RecordState.Merged;
                closed[name] = new ClosedPull(merged, merged ? record.Pull?.HeadSha : null);
            }
        }

        return closed;
    }

    // github:pr/<owner>/<name>/<number> as 'owner/name#number'
    private static string? Name(string key) =>
        key.StartsWith(PullKeyPrefix, StringComparison.Ordinal) && key[PullKeyPrefix.Length..].Split('/') is [var owner, var name, var number]
            && int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0
            ? BoardPr.Format(owner + "/" + name, n)
            : null;

    private sealed record GitHubRead(IReadOnlyList<string> Repos, AudienceScope Audience);
}

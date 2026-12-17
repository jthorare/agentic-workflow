using System.Globalization;
using Aw.Context.Core.Audience;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Sync;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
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
internal sealed class ContextOpenPrIndex(IApprovedProfile approvals, IContextEngine engine) : IOpenPrIndex
{
    private const string GithubSource = "github";
    private const string PullKeyPrefix = "github:pr/";

    public async ValueTask<Result<IReadOnlyDictionary<string, bool>?>> Closed(IReadOnlyList<string> prs, CancellationToken cancellationToken)
    {
        var approved = await approvals.ForRead(cancellationToken).ConfigureAwait(false);
        if (approved.IsError || approved.Value is not { } loaded)
        {
            return approved.IsError ? approved.Error : Unknown();
        }

        ProfileRepoEntry[] entries = [.. (loaded.Profile.Repos ?? []).Select(static r => new ProfileRepoEntry(r.Name, r.Path))];
        var settings = engine.CheckSettings(loaded.Profile.Context, entries);
        if (settings.IsError || settings.Value.GitHub is not { Repos: { Count: > 0 } repos })
        {
            return Unknown();   // why: a context section that doesn't check is the profile's problem, shown by doctor; the sweep only waits
        }

        var scope = new ContextScope(loaded.Profile.Context, ScopeRules.Usable(entries), new ContextCaller(ContextCallerKind.Service, Repo: null, ContextClient.Service));
        var progress = await engine.Progress(scope, cancellationToken).ConfigureAwait(false);
        if (progress.IsError)
        {
            return progress.Error;
        }

        return Trusted(progress.Value) ? await Stored(settings.Value, scope, Keys(prs, repos), cancellationToken).ConfigureAwait(false) : Unknown();
    }

    private static Result<IReadOnlyDictionary<string, bool>?> Unknown() => Results.Success<IReadOnlyDictionary<string, bool>?>(value: null);

    // why: a failed pull commits nothing, so the phase (Usable, Complete) stays where the last good pull left it; only the failure count and the last error say the source is down
    private static bool Trusted(IReadOnlyList<SourceProgress> sources) =>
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

    // the human's audiences (what the PR review page reads with) over the stored PR records of the keys
    private async ValueTask<Result<IReadOnlyDictionary<string, bool>?>> Stored(ContextSettings settings, ContextScope scope, List<RecordKey> keys, CancellationToken cancellationToken)
    {
        var allowed = await RecordMask.Allowed(settings, scope.Repos, ContextCallerKind.Human, cancellationToken).ConfigureAwait(false);
        if (allowed.IsError)
        {
            return allowed.Error;
        }

        var records = await engine.StoredPulls(keys, new AudienceScope(allowed.Value), cancellationToken).ConfigureAwait(false);
        if (records.IsError)
        {
            return records.Error;
        }

        var closed = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var record in records.Value)
        {
            if (record.State is RecordState.Closed or RecordState.Merged && Name(record.Key.Value) is { } name)
            {
                closed[name] = record.State is RecordState.Merged;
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
}

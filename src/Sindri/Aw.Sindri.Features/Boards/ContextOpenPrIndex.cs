using System.Globalization;
using Aw.Context.Core.Audience;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The open PRs of the synced repos as the owner would see them (<c language="text">IContextEngine.OpenPulls</c> with the human's audiences), read only when the answer can say a
/// PR closed: a profile with a GitHub source naming repos, and that source usable with a full read done.
/// </summary>
/// <param name="approvals">The profile: the repos and the context settings.</param>
/// <param name="engine">Context's facade: the settings check, the GitHub source's state and the open PR records.</param>
internal sealed class ContextOpenPrIndex(IApprovedProfile approvals, IContextEngine engine) : IOpenPrIndex
{
    private const string GithubSource = "github";
    private const string PullKeyPrefix = "github:pr/";

    public async ValueTask<Result<OpenPrSnapshot?>> Read(CancellationToken cancellationToken)
    {
        var approved = await approvals.ForRead(cancellationToken).ConfigureAwait(false);
        if (approved.IsError || approved.Value is not { } loaded)
        {
            return approved.IsError ? approved.Error : Results.Success<OpenPrSnapshot?>(value: null);
        }

        ProfileRepoEntry[] entries = [.. (loaded.Profile.Repos ?? []).Select(static r => new ProfileRepoEntry(r.Name, r.Path))];
        var settings = engine.CheckSettings(loaded.Profile.Context, entries);
        if (settings.IsError || settings.Value.GitHub is not { Repos: { Count: > 0 } repos })
        {
            return Results.Success<OpenPrSnapshot?>(value: null);   // why: a context section that doesn't check is the profile's problem, shown by doctor; the sweep only waits
        }

        var scope = new ContextScope(loaded.Profile.Context, ScopeRules.Usable(entries), new ContextCaller(ContextCallerKind.Service, Repo: null, ContextClient.Service));
        var progress = await engine.Progress(scope, cancellationToken).ConfigureAwait(false);
        if (progress.IsError || progress.Value.FirstOrDefault(static p => p.Source.Value == GithubSource) is not { Usable: true, Complete: true })
        {
            return progress.IsError ? progress.Error : Results.Success<OpenPrSnapshot?>(value: null);
        }

        return await Open(settings.Value, scope, repos, cancellationToken).ConfigureAwait(false);
    }

    // the human's audiences (what the PR review page reads with) over the open PR records
    private async ValueTask<Result<OpenPrSnapshot?>> Open(ContextSettings settings, ContextScope scope, IReadOnlyList<string> repos, CancellationToken cancellationToken)
    {
        var allowed = await RecordMask.Allowed(settings, scope.Repos, ContextCallerKind.Human, cancellationToken).ConfigureAwait(false);
        if (allowed.IsError)
        {
            return allowed.Error;
        }

        var records = await engine.OpenPulls(new AudienceScope(allowed.Value), cancellationToken).ConfigureAwait(false);
        if (records.IsError)
        {
            return records.Error;
        }

        var open = records.Value.Select(static r => Name(r.Key.Value)).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return new OpenPrSnapshot(open, repos.Select(static r => r.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal));
    }

    // github:pr/<owner>/<name>/<number> as 'owner/name#number'
    private static string? Name(string key) =>
        key.StartsWith(PullKeyPrefix, StringComparison.Ordinal) && key[PullKeyPrefix.Length..].Split('/') is [var owner, var name, var number]
            && int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0
            ? BoardPr.Format(owner + "/" + name, n)
            : null;
}

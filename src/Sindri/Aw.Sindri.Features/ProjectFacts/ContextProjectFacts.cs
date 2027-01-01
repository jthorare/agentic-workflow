using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Projects;
using Aw.Context.Core.Sources;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Projects.Facts;

namespace Aw.Sindri.Features.ProjectFacts;

/// <summary>
/// The facts port over Context's IContextEngine (projects page spec §6.1): Projects for the stored projects, Progress for the freshness line,
/// both under the current caller's scope (mapped as ContextCalls' ContextScopes maps it; slices don't share types), so the audience rule applies as for any record read. Reads only stored data.
/// Any failure (no profile, Context down) is SND-PROJECT-002 carrying the cause's code, the page's "by name only" state.
/// </summary>
/// <param name="approvals">The profile.</param>
/// <param name="callers">The current caller.</param>
/// <param name="engine">Context's facade.</param>
internal sealed class ContextProjectFacts(IApprovedProfile approvals, ICallerContextAccessor callers, IContextEngine engine) : IProjectFacts
{
    private const string UserPrefix = "linear:user/";

    public async ValueTask<Result<ProjectFactsSnapshot>> Read(IReadOnlyList<string> attached, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(attached);
        var scope = await Scope(cancellationToken).ConfigureAwait(false);
        if (scope.IsError)
        {
            return Unavailable(scope.Error);
        }

        // why: an attached key that isn't a record key can't be in the store; Context leaves unknown keys out, so this does too
        RecordKey[] keys = [.. attached.Select(static k => RecordKey.TryFrom(k, out var key) ? (RecordKey?)key : null).OfType<RecordKey>()];
        var answer = await engine.Projects(new ProjectFactsRequest(keys), scope.Value, cancellationToken).ConfigureAwait(false);
        if (answer.IsError)
        {
            return Unavailable(answer.Error);
        }

        var a = answer.Value;
        // why: Context returns only the requested keys in Projects; the ones the owner leads are only in Catalog, and the snapshot's Projects is "led, then attached"
        LinearProjectFact[] projects = [.. a.Catalog.Where(static f => f.LeadIsOwner).Concat(a.Projects).Select(f => Fact(f, a.PrWindowDays)).DistinctBy(static f => f.Key, StringComparer.Ordinal)];
        return new ProjectFactsSnapshot(Person(a.Owner), projects, [.. a.Catalog.Select(f => Fact(f, a.PrWindowDays))], a.Teams, a.FirstReadDone);
    }

    public async ValueTask<Result<IReadOnlyList<ProjectSourceFreshness>>> Freshness(CancellationToken cancellationToken)
    {
        var scope = await Scope(cancellationToken).ConfigureAwait(false);
        if (scope.IsError)
        {
            return Unavailable(scope.Error);
        }

        var progress = await engine.Progress(scope.Value, cancellationToken).ConfigureAwait(false);
        if (progress.IsError)
        {
            return Unavailable(progress.Error);
        }

        return progress.Value.Where(static p => Shown(p.Source)).Select(static p => new ProjectSourceFreshness(p.Source.Value, p.Usable, p.LastSync, p.LastCode)).ToList();
    }

    public async ValueTask<Result<IReadOnlyList<ProjectUpdate>>> Updates(string linearKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(linearKey);
        if (!RecordKey.TryFrom(linearKey, out var key))
        {
            return Results.Success<IReadOnlyList<ProjectUpdate>>([]);
        }

        var scope = await Scope(cancellationToken).ConfigureAwait(false);
        if (scope.IsError)
        {
            return Unavailable(scope.Error);
        }

        // why: asking for the key as attached keeps the audience rule: Context reads updates only for a project the caller's catalog holds
        var answer = await engine.Projects(new ProjectFactsRequest([key]) { UpdatesOf = key }, scope.Value, cancellationToken).ConfigureAwait(false);
        if (answer.IsError)
        {
            return Unavailable(answer.Error);
        }

        return answer.Value.Updates.Select(static u => new ProjectUpdate(u.Id.Value, u.Health, u.Body, UserPrefix + u.AuthorId.Value, u.CreatedAt)).ToList();
    }

    private async ValueTask<Result<ContextScope>> Scope(CancellationToken cancellationToken)
    {
        var approved = await approvals.Latest(cancellationToken).ConfigureAwait(false);
        if (approved.IsError || approved.Value is not { } loaded)
        {
            return approved.IsError ? approved.Error : SindriErrors.ProfileMissing.With("no profile yet (fix: sindri repo add <path>)");
        }

        // why: the projects read needs the audience rule and the repo, not each repo's index globs, so the entries carry name and path only
        ProfileRepoEntry[] repos = [.. (loaded.Profile.Repos ?? []).Select(static r => new ProfileRepoEntry(r.Name, r.Path))];
        return new ContextScope(loaded.Profile.Context, ScopeRules.Usable(repos), Caller(callers.Current));
    }

    private static ContextCaller Caller(CallerContext? caller) => caller switch
    {
        { Class: CallerClass.Human or CallerClass.RemoteHuman } => new ContextCaller(ContextCallerKind.Human, Repo: null, ContextClient.Http),
        { Class: CallerClass.Session, IsMate: true } => new ContextCaller(ContextCallerKind.Service, Repo: null, ContextClient.Http),
        { Class: CallerClass.Session } => new ContextCaller(ContextCallerKind.Session, caller.Repo is { } repo && ContextRepoName.TryFrom(repo.Value, out var name) ? name : null, ContextClient.Http),
        _ => new ContextCaller(ContextCallerKind.Service, Repo: null, ContextClient.Service),
    };

    private static Error Unavailable(Error cause) => SindriErrors.ProjectFactsUnavailable.With($"{cause.Code}: {cause.Message}");

    // why: the page's freshness line names the project feed, the issue feed and GitHub (spec §3.1); other feeds aren't the page's
    private static bool Shown(SourceId source) =>
        string.Equals(source.Value, "linear-projects", StringComparison.Ordinal) || string.Equals(source.Value, "linear", StringComparison.Ordinal)
        || source.Value.StartsWith("github", StringComparison.Ordinal);

    private static LinearProjectFact Fact(ProjectFact f, int? prWindowDays) =>
        new(f.Key.Value, f.Title, f.Description, f.Url, f.StateRaw, f.Health, f.DueAt, Person(f.Lead), f.LeadIsOwner, f.UpdatedAt, f.ClosedAt, f.OpenIssues, f.Counting, f.LastActivity,
            f.OpenPrs, f.Repos, f.OpenPrs is null ? null : prWindowDays)
        {
            OpenPrUrls = [.. f.OpenPrKeys.Select(static k => PullUrl(k.Value)).OfType<string>()],
        };

    private static string? PullUrl(string key)
    {
        const string Prefix = "github:pr/";
        var end = key.LastIndexOf('/');
        return key.StartsWith(Prefix, StringComparison.Ordinal) && end > Prefix.Length
            ? $"https://github.com/{key[Prefix.Length..end]}/pull/{key[(end + 1)..]}"
            : null;
    }

    // why: Context's ExternalId is Linear's bare user id; Sindri's ProjectPerson.Ref is the 'linear:user/<id>' form its other records use
    private static ProjectPerson? Person(UserRef? user) => user is { } u ? new ProjectPerson(UserPrefix + u.Id.Value, u.Name) : null;
}

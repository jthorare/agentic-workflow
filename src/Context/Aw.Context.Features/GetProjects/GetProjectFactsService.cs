using Aw.Context.Core.Audience;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Projects;
using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Sync;
using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Context.Features.GetProjects;

/// <summary>
/// The stored projects with their open-issue counts, the owner and where the feeds stand (projects page spec §6.1). It reads the record store only: the audience rule is the one the query's lexical leg applies
/// (the profile's repos and Linear teams; a session sees only its own repo's), counts are SQL in the store, and nothing calls Linear.
/// With 'UpdatesOf' set, the answer also carries that project's newest stored project updates (at most <see cref="UpdatesLimit"/>), only when the project is in the caller's catalog.
/// 'FirstReadDone' is the stored projects cursor having moved past its Recent phase, whether or not a feed is configured; 'Counting' is the Linear issue feed not having (its one-time re-read for project links, spec §4.3), the same for every project.
/// </summary>
internal sealed class GetProjectFactsService(IRecordStore store, ISourceIdentityStore identities, IIndexSync sync, ILinearProjectUpdateStore updates) : IService<GetProjectFactsRequest, ProjectFactsAnswer>
{
    /// <summary>The most project updates one answer carries.</summary>
    internal const int UpdatesLimit = 20;

    private const string UserPrefix = "linear:user/";
    private const string ProjectPrefix = "linear:project/";

    public async ValueTask<Result<ProjectFactsAnswer>> Handle(GetProjectFactsRequest request, CancellationToken cancellationToken)
    {
        var scope = request.Scope;
        var settings = SettingsReader.Read(scope.Settings);
        if (settings.IsError)
        {
            return settings.Error;
        }

        if (ScopeRules.SessionsOff(settings.Value, scope.Caller) is { } off)
        {
            return off;
        }

        var audience = await AudienceOf(settings.Value, scope, cancellationToken).ConfigureAwait(false);
        var rows = audience.IsError ? audience.Error : await store.ProjectFacts(LinearSourceIds.Projects, new RecordAudience(audience.Value.Allowed, audience.Value.Records), cancellationToken).ConfigureAwait(false);
        var identity = rows.IsError ? rows.Error : await identities.Read(LinearSourceIds.Identity, cancellationToken).ConfigureAwait(false);
        var progress = identity.IsError ? identity.Error : await sync.Progress(scope, cancellationToken).ConfigureAwait(false);
        var position = progress.IsError ? progress.Error : await store.Position(LinearSourceIds.Projects, cancellationToken).ConfigureAwait(false);
        if (position.IsError)
        {
            return position.Error;
        }

        // why: the stored cursor outlives the feed list, which has no projects feed while the profile has Linear teams but no token (#1734)
        var firstReadDone = SourceProgress.From(LinearSourceIds.Projects, position.Value.Phase, lastSync: null, lastCode: null).Usable;
        var counting = progress.Value.Any(p => p.Source == LinearSourceIds.Issues && !p.Usable);
        var owner = identity.Value is { } known ? new UserRef(Id(known.UserRef), known.Name) : (UserRef?)null;
        // why: with no GitHub repo read there are no PR records, so no count rather than a count of 0
        var prs = settings.Value.GitHub is { Repos.Count: > 0 };
        var catalog = rows.Value.Select(row => Fact(row, owner, counting, prs)).ToList();
        var byKey = catalog.ToDictionary(f => f.Key);
        var attached = request.Request.Attached.Distinct().Where(byKey.ContainsKey).Select(k => byKey[k]).ToList();
        var answer = new ProjectFactsAnswer(owner, attached, catalog, settings.Value.LinearTeams, firstReadDone, prs ? settings.Value.Index.WindowDays : null);
        var posted = await UpdatesOf(request.Request.UpdatesOf, byKey, cancellationToken).ConfigureAwait(false);
        return posted.Map(updates => answer with { Updates = updates });
    }

    // why: the catalog is already under the audience rule, so a project the caller can't see (or the store doesn't hold) reads no updates
    private async ValueTask<Result<IReadOnlyList<LinearProjectUpdateRow>>> UpdatesOf(RecordKey? key, Dictionary<RecordKey, ProjectFact> visible, CancellationToken cancellationToken)
    {
        if (key is not { } asked || !visible.ContainsKey(asked) || !asked.Value.StartsWith(ProjectPrefix, StringComparison.Ordinal) || LinearRecordKeys.BareId(asked) is not { } id)
        {
            return Results.Success<IReadOnlyList<LinearProjectUpdateRow>>([]);
        }

        return await updates.ForProject(id, UpdatesLimit, cancellationToken).ConfigureAwait(false);
    }

    private static ProjectFact Fact(ProjectRow row, UserRef? owner, bool counting, bool prs)
    {
        var lead = row.LeadRef is { } reference ? new UserRef(Id(reference), row.LeadName) : (UserRef?)null;
        DateTimeOffset?[] changes = [row.UpdatedAt, row.NewestIssueAt, prs ? row.NewestPrAt : null];
        var activity = changes.Max() ?? row.UpdatedAt;
        return new ProjectFact(
            row.Key, row.Title, row.Description, row.Url, row.StateRaw, row.Health, row.DueAt is { } due ? new DateTimeOffset(due.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) : null,
            lead, LeadIsOwner: lead is { } l && owner is { } o && l.Id.Equals(o.Id), row.UpdatedAt, row.ClosedAt, row.OpenIssues, prs ? row.OpenPrs : null, activity, prs ? row.PrRepos ?? [] : null, counting);
    }

    private static ExternalId Id(string userRef) => ExternalId.From(userRef.StartsWith(UserPrefix, StringComparison.Ordinal) ? userRef[UserPrefix.Length..] : userRef);

    // why: a session reads only its own repo's audiences, a human every repo of the profile; the policy gives a repo the profile doesn't name nothing
    private static async ValueTask<Result<AudienceScope>> AudienceOf(ContextSettings settings, ContextScope scope, CancellationToken cancellationToken)
    {
        var asked = scope.Repos.Where(r => scope.Caller.Kind != ContextCallerKind.Session || (scope.Caller.Repo is { } own && r.Name.Equals(own))).ToList();
        var allowed = await RecordMask.Allowed(settings, asked, scope.Caller.Kind, cancellationToken).ConfigureAwait(false);
        return allowed.IsError ? allowed.Error : new AudienceScope(allowed.Value);
    }
}

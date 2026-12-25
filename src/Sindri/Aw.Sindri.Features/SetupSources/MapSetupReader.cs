using Aw.CodeIndex.Core.Facade;
using Aw.Context.Core;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Extract;
using Aw.Context.Core.Facade;
using Aw.Kernel;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Jobs;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.SetupSources;

/// <summary>
/// What the setup list reads of the context map: whether the engine's stored state holds a current map (through the facade, as a service sees the whole map), and while it doesn't,
/// the build jobs: a map build or a code index build of a mapped repo (the first map builds after it, #3112) running is "building" with its stage and its n/N when its
/// lines say so; a failed latest one is "failed". With no approved profile or no repo there is nothing to build from.
/// </summary>
/// <param name="approvals">The approved profile (its context section and repos make the scope).</param>
/// <param name="engine">The context engine.</param>
/// <param name="jobs">The 'jobs' view.</param>
/// <param name="pauses">The paused services: the first map waits on the context-map-refresh service's next tick, which a pause stops (#3593).</param>
/// <param name="time">The clock: the gap before that tick reads building only while the index build ended recently (#3593).</param>
internal sealed class MapSetupReader(IApprovedProfile approvals, IContextEngine engine, IJobViews jobs, IServicePauses pauses, TimeProvider time)
{
    // Two of the context-map-refresh service's one-minute ticks: past that, a tick decided not to start the map (a backoff after a failed map, say), so the step shows the last try again.
    private static readonly TimeSpan _tickGap = TimeSpan.FromMinutes(2);

    private static readonly JobKind _build = JobKind.From("BuildContextMap");

    // The first map is built by the context-map-refresh service's job, not a BuildContextMap job (#3322); both read as a map build.
    private static readonly JobKind _refresh = JobKind.From("RefreshContextMap");

    // The code index's build job (its slice owns the kind; AW1003 keeps slices off each other's types).
    private static readonly JobKind _index = JobKind.From("BuildCodeIndex");

    internal async ValueTask<Result<MapFact>> Read(CancellationToken cancellationToken)
    {
        var fact = await Phase(cancellationToken).ConfigureAwait(false);
        if (fact.IsError)
        {
            return fact;
        }

        var approved = await approvals.Latest(cancellationToken).ConfigureAwait(false);
        var state = fact.Value.Phase switch
        {
            MapPhase.Built => SetupState.Done,
            MapPhase.Building => SetupState.Running,
            MapPhase.Failed => SetupState.Failed,
            MapPhase.Waiting or MapPhase.NotBuilt => SetupState.Todo,
            _ => throw new InvalidOperationException("Not a map phase"),
        };
        var repos = approved.IsSuccess ? approved.Value?.Profile.Repos ?? [] : [];
        return fact.Value with { Items = new SetupItems([.. repos.Select(r => new SetupItem(r.Name, state, Detail: null))]) };
    }

    private async ValueTask<Result<MapFact>> Phase(CancellationToken cancellationToken)
    {
        var approved = await approvals.Latest(cancellationToken).ConfigureAwait(false);
        if (approved.IsError)
        {
            return approved.Error;
        }

        if (approved.Value is not { } loaded || (loaded.Profile.Repos?.Count ?? 0) == 0)
        {
            return new MapFact(MapPhase.Waiting);
        }

        var status = await engine.MapStatus(anchor: null, Scope(loaded.Profile), cancellationToken).ConfigureAwait(false);
        if (status.IsSuccess)
        {
            return new MapFact(MapPhase.Built);
        }

        return status.Error.Code == ContextErrors.NoMap.Code ? await Builds(loaded.Profile, cancellationToken).ConfigureAwait(false) : status.Error;
    }

    // The approved profile's scope as a service reads it (the deny globs apply), as doctor builds it.
    private static ContextScope Scope(SindriProfile profile) =>
        new(profile.Context, ScopeRules.Usable([.. (profile.Repos ?? []).Select(r => new ProfileRepoEntry(r.Name, r.Path, RepoDenyGlobs.For(profile, r), [.. RepoConcepts.For(profile, r).Select(c => ConceptPin.Of(c.Id is { } id ? ConceptId.From(id.Value) : null, c.Name, c.Summary, c.Features, c.Paths).Declaring(c.DependsOn, c.Owns).WithAliases(c.Aliases))], DemotePaths: RepoDemoteGlobs.For(profile, r)) { Roles = RepoRoleSets.For(profile, r) is { } sets ? [.. sets.Select(x => new RepoRole(x.Name, x.Demoted, x.Globs))] : null })]), new ContextCaller(ContextCallerKind.Service, Repo: null, ContextClient.Service));

    // No map yet: a running map build (a BuildContextMap or a RefreshContextMap job, #3322) is under way, else a running code index build of a mapped repo (#3112); else the newest ended build says whether the last try failed.
    private async ValueTask<Result<MapFact>> Builds(SindriProfile profile, CancellationToken cancellationToken)
    {
        var builds = await jobs.List(state: null, _build, cancellationToken).ConfigureAwait(false);
        if (builds.IsError)
        {
            return builds.Error;
        }

        var refreshes = await jobs.List(state: null, _refresh, cancellationToken).ConfigureAwait(false);
        if (refreshes.IsError)
        {
            return refreshes.Error;
        }

        var maps = builds.Value.Concat(refreshes.Value).ToList();

        var indexes = await jobs.List(state: null, _index, cancellationToken).ConfigureAwait(false);
        if (indexes.IsError)
        {
            return indexes.Error;
        }

        if (maps.FirstOrDefault(static j => j.State == JobState.Running) is { } running)
        {
            // The newest files line (#3433), the one the whole map's 'building' answer reads too; a repo with no files (0/0) gives no count.
            var files = MapBuildFiles.Newest(running.Progress.OrderBy(static l => l.Round).Select(static l => l.Line));
            return new MapFact(MapPhase.Building, files is { Total: > 0 } ? new SetupProgress(files.Done, files.Total, "files") : null) { Stage = MapStage.Map };
        }

        var mapped = IndexedRepos(profile);
        var ours = indexes.Value.Where(j => mapped.Exists(r => IndexBuildWords.IsBuildOf(j, r))).ToList();
        if (ours.FirstOrDefault(static j => j.State == JobState.Running) is { } indexing)
        {
            var files = IndexBuildFiles.Newest(indexing.Progress.OrderBy(static l => l.Round).Select(static l => l.Line));
            return new MapFact(MapPhase.Building, files is { Total: > 0 } ? new SetupProgress(files.Done, files.Total, "files") : null) { Stage = MapStage.Index };
        }

        var lastMap = Ended(maps);
        var lastIndex = Ended(ours);
        return await FirstTickDue(lastMap, lastIndex, cancellationToken).ConfigureAwait(false) ? new MapFact(MapPhase.Building) { Stage = MapStage.Map } : LastTry(lastMap, lastIndex);
    }

    // The repos whose index builds count; with the code index off, an old index job says nothing about the map.
    private static List<string> IndexedRepos(SindriProfile profile) =>
        CodeSettings.Off(profile) ? [] : [.. (profile.Repos ?? []).Select(static r => r.Name)];

    // #3593: the first map starts on the context-map-refresh service's next tick (it runs every minute), not chained off the index build. In that gap nothing runs; the step reads
    // building while the newest index build of a mapped repo succeeded after the newest ended map job, it ended less than two ticks ago and the service is not paused.
    // A pause read that fails counts as paused: show today's answer.
    private async ValueTask<bool> FirstTickDue(JobRow? map, JobRow? index, CancellationToken cancellationToken)
    {
        if (index is not { State: JobState.Succeeded, EndedAt: { } ended } || (map is not null && map.Sequence > index.Sequence) || time.GetUtcNow() - ended >= _tickGap)
        {
            return false;
        }

        var paused = await pauses.Paused(cancellationToken).ConfigureAwait(false);
        return !paused.IsError && !paused.Value.Contains(ServiceName.From("context-map-refresh"));
    }

    // Nothing runs: the newest ended builds say whether the last try failed. A failed index build counts only when no map build ended after it:
    // the index rebuilds on every commit, and its success must not hide a failed map.
    private static MapFact LastTry(JobRow? map, JobRow? index)
    {
        var failed = index is { State: JobState.Failed } && (map is null || index.Sequence > map.Sequence) ? index : map is { State: JobState.Failed } ? map : null;
        return failed is null ? new MapFact(MapPhase.NotBuilt) : new MapFact(MapPhase.Failed, FailureCode: failed.Code) { Stage = ReferenceEquals(failed, index) ? MapStage.Index : MapStage.Map };
    }

    // The newest build that was not cancelled (the running ones were read before), as the map step read it before #3112.
    private static JobRow? Ended(IEnumerable<JobRow> builds) =>
        builds.Where(static j => j.State != JobState.Cancelled).MaxBy(static j => j.Sequence);
}

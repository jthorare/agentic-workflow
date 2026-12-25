using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Ports;
using Aw.CodeIndex.Core.Values;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Jobs;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Views;
using Microsoft.Extensions.Logging;
using IndexRepoHead = Aw.CodeIndex.Core.Model.RepoHead;

namespace Aw.Sindri.Features.CodeIndexJobs;

/// <summary>
/// The 'code-index-main-move' background service (code index spec §6.1): when a registered repo's checkout moved along its default branch past the commit its index describes, it starts a 'BuildCodeIndex'
/// job of key 'index:&lt;repo&gt;' as itself, through the command chain. Each repo is decided on its own by <see cref="MainMoveDecision"/> (a running build first, then nothing when the index is at the head, then the
/// backoff after failures in a row; a build a restart interrupted is no failure, and the next tick starts it again). A layer that became buildable
/// (found by the facade's probe) starts a layers-only build at the same commit. Embeddings are not this service's: the 'code-index-embed' service finishes them (spec §6.3). A repo on a feature branch is built at the default branch's tip (#3181, #5614); one with no default branch commit starts nothing and is named in the summary.
/// A build of a moved main waits as <see cref="BuildPace"/> says, unless a person or a session asked for the run.
/// Three failed builds in a row for a repo that still needs one fail the run (needs-you 'failure:service:code-index-main-move'). A tick reads the heads, the stored index heads and the jobs once.
/// </summary>
/// <param name="scopes">The profile's scope and the caller.</param>
/// <param name="index">The code index: its stored heads.</param>
/// <param name="heads">The repos' live heads.</param>
/// <param name="jobs">The 'jobs' view.</param>
/// <param name="start">The BuildCodeIndex command chain.</param>
/// <param name="pace">When a build of a moved main starts; its clock dates the backoff too.</param>
/// <param name="logger">Logs a 409 that is not "the build is already running".</param>
internal sealed partial class CodeIndexMainMoveService(CodeIndexJobScopes scopes, ICodeIndex index, IRepoHeads heads, IJobViews jobs, IService<BuildCodeIndexRequest, JobStartedResponse> start, BuildPace pace, ILogger<CodeIndexMainMoveService> logger) : IScheduledService
{
    private const int RecentRuns = 8;

    // the wait between layers-only builds
    private static readonly TimeSpan _hold = TimeSpan.FromMinutes(10);

    // graphify, the sandbox or the model pin are missing: setup can fix them (spec §6.3)
    private static readonly HashSet<string> _fixableCodes = new(StringComparer.Ordinal) { "SND-CODEIDX-007", "SND-CODEIDX-008", "SND-CODEIDX-009" };

    internal static ServiceName ServiceId { get; } = MainMovePause.Service;

    /// <summary>What the service does, as GET /sindri/services says it.</summary>
    public const string Description = "Starts a code-index update for each repo whose main branch moved.";

    /// <summary>Runs without a profile entry, every minute: a tick is one heads read, one stored-heads read and one jobs read.</summary>
    internal static BuiltInService BuiltIn { get; } = new(ServiceId, new Cadence(TimeSpan.FromMinutes(1)), Description);

    public ServiceName Identity() => ServiceId;

    public async ValueTask<Result<ScheduledResult>> Run(ScheduledRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (await scopes.Off(cancellationToken).ConfigureAwait(false))
        {
            return CodeIndexOff.Run(run, ServiceId);
        }

        var scope = await scopes.Current(cancellationToken).ConfigureAwait(false);
        if (scope.IsError || scope.Value.Repos.Count == 0)
        {
            // no profile, or no repo, is nothing to index, not a failed run (a failed run would land in needs-you every tick)
            return scope.IsError && scope.Error.Code != SindriErrors.ProfileMissing.Code ? scope.Error : ScheduledResult.Quiet;
        }

        var read = await Read(scope.Value, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var reads = read.Value;
        var tally = new Tally();
        foreach (var head in reads.Live)
        {
            var step = await Step(head, reads, run.Manual, cancellationToken).ConfigureAwait(false);
            if (step.IsError)
            {
                return step.Error;
            }

            tally.Add(head.Repo.Value, step.Value);
        }

        return tally.Failing.Count > 0
            ? SindriErrors.ServiceFailed.With($"{ServiceId.Value}: the last builds of {string.Join(", ", tally.Failing)} failed {IndexOutlookRules.FailuresToBroken} times in a row; the next try backs off")
            : new ScheduledResult(tally.Started.Count == 0, tally.Summary());
    }

    private async ValueTask<Result<Reads>> Read(CodeIndexScope scope, CancellationToken cancellationToken)
    {
        var live = await heads.Heads(scope.Repos, cancellationToken).ConfigureAwait(false);
        var recorded = await index.Heads(scope, cancellationToken).ConfigureAwait(false);
        var builds = await jobs.List(state: null, IndexJobs.BuildKind, cancellationToken).ConfigureAwait(false);
        if (live.IsError || recorded.IsError || builds.IsError)
        {
            return live.IsError ? live.Error : recorded.IsError ? recorded.Error : builds.Error;
        }

        return new Reads(live.Value, recorded.Value, builds.Value, await Buildable(scope, builds.Value, cancellationToken).ConfigureAwait(false), await Restamped(scope, cancellationToken).ConfigureAwait(false));
    }

    // The repos whose index was built under other structure rules than the parser has now (#5614): each is rebuilt on its own at the default tip. A stamp read that fails is no news.
    // This is this service's own input to the shared decision: the context-map refresh never sees it, and a single repo is never empty, so the empty-heads gate stays out of the way.
    // The facade fails the whole read when one repo's header can't be read, so a failed read is retried repo by repo: one bad index never hides another repo's change.
    private async ValueTask<HashSet<string>> Restamped(CodeIndexScope scope, CancellationToken cancellationToken)
    {
        var stamps = await index.StructureStamps(scope, cancellationToken).ConfigureAwait(false);
        if (stamps.IsSuccess)
        {
            return Changed(stamps.Value);
        }

        var changed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var repo in scope.Repos)
        {
            var one = await index.StructureStamps(scope with { Repos = [repo] }, cancellationToken).ConfigureAwait(false);
            if (one.IsError)
            {
                LogStampRead(logger, repo.Name.Value, one.Error.Code, one.Error.Message);
                continue;
            }

            changed.UnionWith(Changed(one.Value));
        }

        return changed;
    }

    private static HashSet<string> Changed(IReadOnlyList<StructureStampCheck> stamps) => [.. stamps.Where(static s => s.Changed).Select(static s => s.Repo.Value)];

    [LoggerMessage(Level = LogLevel.Warning, Message = "code-index-main-move: the structure stamp of {Repo} could not be read ({Code}), so a parser change does not rebuild it this tick: {Detail}")]
    private static partial void LogStampRead(ILogger logger, string repo, string code, string? detail);

    // The probe runs only when a graph or embeddings layer is unavailable for a fixable cause (SND-CODEIDX-007 to 009) and that repo's newest build ended at least ten minutes ago; a probe that fails is no news.
    private async ValueTask<HashSet<string>> Buildable(CodeIndexScope scope, IReadOnlyList<JobRow> builds, CancellationToken cancellationToken)
    {
        var status = await index.Status(scope, cancellationToken).ConfigureAwait(false);
        var now = pace.Now;
        if (status.IsError || !status.Value.Repos.Any(r => Fixable(r) && Settled(builds, r.Repo.Value, now)))
        {
            return [];
        }

        var probes = await index.ProbeLayers(scope, cancellationToken).ConfigureAwait(false);
        return probes.IsError ? [] : [.. probes.Value.Where(static p => p.Buildable.Count > 0).Select(static p => p.Repo.Value)];
    }

    private static bool Fixable(CodeIndex.Core.Facade.RepoStatus repo) => repo.Layers.Any(static l =>
        l.Layer is LayerName.Graph or LayerName.Embeddings && l.State == LayerState.Unavailable && l.Code is not null && _fixableCodes.Contains(l.Code));

    private static bool Settled(IReadOnlyList<JobRow> builds, string repo, DateTimeOffset now) =>
        !builds.Any(j => IndexJobs.IsOf(j, repo) && (j.State == JobState.Running || (j.EndedAt is { } ended && now < ended + _hold)));

    private async ValueTask<Result<RepoStep>> Step(IndexRepoHead head, Reads reads, bool manual, CancellationToken cancellationToken)
    {
        var stored = reads.Recorded.FirstOrDefault(h => h.Repo == head.Repo)?.Commit;
        if (IndexJobs.BuildCommit(head) is not { } commit)
        {
            return new RepoStep(Elsewhere: true);
        }

        var repo = head.Repo.Value;
        List<JobRow> mine = [.. reads.Builds.Where(j => IndexJobs.IsOf(j, repo))];
        var due = new Due(reads.Buildable.Contains(repo), reads.Restamped.Contains(repo));
        var waits = Waits(repo, commit, stored, mine, due);
        var (action, failing) = Decide(repo, commit, stored, mine, due);
        if (action != MainMoveAction.Start || (waits && !manual))
        {
            return new RepoStep(Failing: failing);
        }

        var response = await start.Handle(new BuildCodeIndexRequest(repo, commit.Value), cancellationToken).ConfigureAwait(false);
        if (response.IsError)
        {
            return response.Error.Code != SindriErrors.JobConflict.Code ? response.Error : Conflict(response.Error);
        }

        pace.Reset(repo);
        return new RepoStep(Started: true, Failing: failing);
    }

    // Only a moved main waits. A build that failed or that a restart interrupted is not held back: the backoff decides it.
    private bool Waits(string repo, CommitSha commit, CommitSha? stored, List<JobRow> mine, Due due)
    {
        if (stored is not { } at || at == commit || due.RulesChanged)
        {
            pace.Reset(repo);
            return false;
        }

        var newest = mine.Where(static j => j.EndedAt is not null).MaxBy(static j => j.EndedAt);
        var held = pace.Waits(repo, commit.Value, newest?.State == JobState.Succeeded ? newest.EndedAt : null);
        return held && (newest is null || newest.State == JobState.Succeeded);
    }

    // The repo's own decision: the stored index against the head, the key's running and ended builds.
    private (MainMoveAction Action, bool Failing) Decide(string repo, CommitSha commit, CommitSha? stored, List<JobRow> mine, Due due)
    {
        var finished = IndexBuildTries.Of(mine).Take(RecentRuns).ToList();
        var now = pace.Now;
        var onDefault = new Dictionary<string, string>(StringComparer.Ordinal) { [repo] = commit.Value };
        var attempts = finished.Select(static j => new SyncAttempt(j.State == JobState.Failed, j.EndedAt ?? default)).ToList();
        var input = new MainMoveInput(onDefault, Recorded(repo, stored, withheld: Recovers(due.LayerBuildable, stored, commit, finished, now)), due.RulesChanged);
        var action = MainMoveDecision.Decide(input, mine.Exists(static j => j.State == JobState.Running), attempts, now);
        return (action, action != MainMoveAction.Nothing && MainMoveDecision.FailedInARow(attempts) >= IndexOutlookRules.FailuresToBroken);
    }

    // The stored head as the shared decision reads it: none when a layers-only build is due, so the same function starts it.
    private static Dictionary<string, string>? Recorded(string repo, CommitSha? stored, bool withheld) =>
        stored is { } sha && !withheld ? new Dictionary<string, string>(StringComparer.Ordinal) { [repo] = sha.Value } : null;

    // A layer that was unavailable and can be built now starts a layers-only build at the same commit, at most every ten minutes (the newest job decides).
    private static bool Recovers(bool layerBuildable, CommitSha? stored, CommitSha commit, List<JobRow> finished, DateTimeOffset now) =>
        layerBuildable && stored == commit && (finished.Count == 0 || now >= finished[0].EndedAt + _hold);

    // 409 with 'runningJob' is the same build running: nothing to say. Any other 409 is logged, and not retried this tick.
    private RepoStep Conflict(Error error)
    {
        if (error.Extensions is null || !error.Extensions.Any(static e => e.Key == "runningJob"))
        {
            LogConflict(logger, error.Code, error.Message);
        }

        return default;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "code-index-main-move: the build was refused with {Code} and is not retried this tick: {Detail}")]
    private static partial void LogConflict(ILogger logger, string code, string? detail);

    private sealed record Reads(IReadOnlyList<IndexRepoHead> Live, IReadOnlyList<RecordedHead> Recorded, IReadOnlyList<JobRow> Builds, HashSet<string> Buildable, HashSet<string> Restamped);

    // What besides a moved head makes a repo due: a layer that became buildable, or an index built under other structure rules.
    private readonly record struct Due(bool LayerBuildable, bool RulesChanged);

    private readonly record struct RepoStep(bool Started = false, bool Elsewhere = false, bool Failing = false);

    private sealed class Tally
    {
        internal List<string> Started { get; } = [];

        internal List<string> Elsewhere { get; } = [];

        internal List<string> Failing { get; } = [];

        internal void Add(string repo, RepoStep step)
        {
            if (step.Started)
            {
                Started.Add(repo);
            }

            if (step.Elsewhere)
            {
                Elsewhere.Add(repo);
            }

            if (step.Failing)
            {
                Failing.Add(repo);
            }
        }

        internal string? Summary()
        {
            var notes = new List<string>();
            if (Started.Count > 0)
            {
                notes.Add("ok: index build started for " + string.Join(", ", Started));
            }

            if (Elsewhere.Count > 0)
            {
                notes.Add("not on trunk, left out: " + string.Join(", ", Elsewhere));
            }

            return notes.Count == 0 ? null : string.Join("; ", notes);
        }
    }
}

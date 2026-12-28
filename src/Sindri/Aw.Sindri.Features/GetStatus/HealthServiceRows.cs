using Aw.Sindri.Core.Health;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.GetStatus;

/// <summary>The 'services' rows health judges: those of the approved profile's services and of the build's built-ins (<see cref="ApprovedServices"/>).</summary>
/// <param name="views">Reads the services view.</param>
/// <param name="builtIns">The build's built-in services.</param>
/// <param name="codeIndex">The code index's health rows; none when the build has no index.</param>
/// <param name="stalled">The agent runs idle past their launch's idle time (issue #1000); none when this build has no launcher.</param>
/// <param name="builds">The running and installed build stamps; none outside an install.</param>
/// <param name="clock">Now, for how long a stalled launch still counts; none counts them all.</param>
/// <param name="sources">The context sources' health rows (#4010); none when the build has no context engine.</param>
internal sealed class HealthServiceRows(IViewReader views, IEnumerable<BuiltInService> builtIns, ICodeIndexHealth? codeIndex = null, IStalledAgentRuns? stalled = null,
    IBuildStamps? builds = null, TimeProvider? clock = null, IContextSourceHealth? sources = null)
{
    /// <summary>What the health reads besides the views and the services: the code index's problems and now (for how long ago a service failed).</summary>
    /// <param name="codeIndexProblems">The code index's problems.</param>
    /// <returns>The context.</returns>
    public HealthContext Context(IReadOnlyList<HealthProblem>? codeIndexProblems) => new(codeIndexProblems, clock?.GetUtcNow());

    /// <summary>What the scheduler would run before it first publishes: the approved profile's services (none when there is no approved profile) and the built-ins, as the services list shows them (#3623).</summary>
    /// <param name="approved">The approved profile, or null.</param>
    /// <returns>One schedule per service.</returns>
    public IReadOnlyList<ServiceSchedule> Scheduled(LoadedProfile? approved) => ServiceSchedule.From(approved?.Profile, builtIns, DateTimeOffset.MinValue);

    /// <summary>The report with the stale build problem (#1032) when the running build is not the one 'bin/cs/current' names.</summary>
    /// <param name="report">The report so far.</param>
    /// <returns>The report; the same one outside an install.</returns>
    public HealthReport WithStaleBuild(HealthReport report) => builds is null ? report : HealthSummary.WithStaleBuild(report, builds.Running(), builds.Installed());

    /// <summary>The report with the pause of the writes (issue 7057): the one that lasts now, or one that ended a short time ago.</summary>
    /// <param name="report">The report so far.</param>
    /// <param name="pause">The last pause, or null.</param>
    /// <returns>The report; the same one when there is nothing to say.</returns>
    public HealthReport WithPause(HealthReport report, LeasePause? pause) => HealthSummary.WithPause(report, pause, clock?.GetUtcNow());

    /// <summary>How many agent runs ended their turn without reporting and are still not ended (issue #1000).</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The count; 0 when this build has no launcher.</returns>
    public async ValueTask<int> Stalled(CancellationToken cancellationToken) => stalled is null ? 0 : (await stalled.Find(cancellationToken).ConfigureAwait(false)).Count;

    /// <summary>How many agent sessions sat idle and were ended with no report, and were not relaunched (issue #1265), from the launches view, read by the idle launches (issue #2786).</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The count; 0 when the launches view can't be read (status is where that is reported).</returns>
    public async ValueTask<int> IdleAgents(CancellationToken cancellationToken)
    {
        var found = await StalledLaunches.Read(views, clock?.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        return found.IsSuccess ? found.Value.Count : 0;
    }

    /// <summary>The rows that count for health.</summary>
    /// <param name="approved">The approved profile, or null before the first approval.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The rows, or null when the view can't be read.</returns>
    public async ValueTask<IReadOnlyList<ServiceRow>?> Read(LoadedProfile? approved, CancellationToken cancellationToken)
    {
        var rows = await views.List<ServiceRow>(ViewNames.Services, cancellationToken).ConfigureAwait(false);
        return rows.IsSuccess ? ApprovedServices.Of(rows.Value, approved, builtIns) : null;
    }

    /// <summary>When each service last ran, from the view the services list reads, so both answers agree (#6434).</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The time per service, null for one that never ran; empty when the view can't be read.</returns>
    public async ValueTask<IReadOnlyDictionary<ServiceName, DateTimeOffset?>> LastRuns(CancellationToken cancellationToken)
    {
        var rows = await views.List<ServiceRow>(ViewNames.Services, cancellationToken).ConfigureAwait(false);
        return rows.IsSuccess ? rows.Value.ToDictionary(static r => r.Name, static r => r.LastRun?.RanAt) : [];
    }

    /// <summary>The code index's problems for the approved profile's repos.</summary>
    /// <param name="approved">The approved profile, or null before the first approval.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The problems; none when there is no index port or nothing to read.</returns>
    public async ValueTask<IReadOnlyList<HealthProblem>> CodeIndexProblems(LoadedProfile? approved, CancellationToken cancellationToken) =>
        codeIndex is null ? [] : await codeIndex.Problems(approved, cancellationToken).ConfigureAwait(false);

    /// <summary>The context sources that need a look, one problem each (#4010).</summary>
    /// <param name="approved">The approved profile, or null before the first approval.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The problems; none when there is no context port or nothing to read.</returns>
    public async ValueTask<IReadOnlyList<HealthProblem>> SourceProblems(LoadedProfile? approved, CancellationToken cancellationToken) =>
        sources is null ? [] : await sources.Problems(approved, cancellationToken).ConfigureAwait(false);
}

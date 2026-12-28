using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Jobs;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Jobs;

namespace Aw.Sindri.Features;

/// <summary>
/// <see cref="IOpenRuns"/> over the live stores (first-run spec decision 11): the launched agent sessions (what scripts/lib/sindri-open-runs.sh counts:
/// a session with a launch), the workflow runs that are running or waiting, and the running jobs, in that order. A code index build or embed is left out: the next process goes on with it, so a restart costs it little (issue 5680); so is a concept scan that only waits for one of them (issue 6321). A superset of the bash guard: a workflow run
/// in a code node or an approval wait has no agent session, and a job has none either. It sits beside the slices because the restart and the
/// GET /sindri/runs/open read both use it.
/// </summary>
/// <param name="snapshot">The collector's last pass.</param>
/// <param name="workflows">The workflows, for each one's name and slug.</param>
/// <param name="runs">The runs in flight.</param>
/// <param name="jobs">The 'jobs' view.</param>
/// <param name="rebuilds">The turn the costly builds take, which knows the jobs that only wait for it.</param>
/// <param name="stops">Which sessions a stop of Sindri ends: one that it keeps (issue 6025) is not open, and one that it ends is named with the reason.</param>
internal sealed class OpenRunsRead(ISessionSnapshot snapshot, IWorkflowStore workflows, IWorkflowRunStore runs, IJobViews jobs, RebuildGate rebuilds, StopProcess.SessionsToEnd stops) : IOpenRuns
{
    private static readonly JobKind[] _resumed = [JobKind.From("BuildCodeIndex"), JobKind.From("EmbedCodeIndex")];

    private const string Unknown = "Sindri can't tell whether it runs in a sandbox";

    // why: its service starts it again after a restart (ContextConceptScanService), so while it only waits, stopping it costs nothing (issue 6321)
    private static readonly JobKind _scan = JobKind.From("ScanContextConcepts");

    public async ValueTask<Result<IReadOnlyList<OpenRun>>> Read(CancellationToken cancellationToken)
    {
        var open = new List<OpenRun>();
        open.AddRange(Sessions(await stops.WhyEnded(cancellationToken).ConfigureAwait(false)));
        var flowing = await WorkflowRuns(cancellationToken).ConfigureAwait(false);
        if (flowing.IsError)
        {
            return flowing.Error;
        }

        open.AddRange(flowing.Value);
        var running = await jobs.List(JobState.Running, kind: null, cancellationToken).ConfigureAwait(false);
        if (running.IsError)
        {
            return running.Error;
        }

        open.AddRange(running.Value.Where(j => !_resumed.Contains(j.Kind) && !(j.Kind == _scan && rebuilds.WaitsForCodeIndex(j.Id))).OrderBy(static j => j.StartedAt).Select(Job));
        return open;
    }

    // why (issue 6025): a stop keeps an agent session that runs outside a sandbox, so it does not hold a restart. One that a stop ends does, and says why.
    private IEnumerable<OpenRun> Sessions(IReadOnlyDictionary<Core.Launch.LaunchId, string?> why)
    {
        foreach (var session in snapshot.Current?.Sessions ?? [])
        {
            if (session.LaunchId is not { } launch || (why.TryGetValue(launch, out var reason) && reason is null))
            {
                continue;
            }

            var title = string.IsNullOrWhiteSpace(session.Title) ? session.Ref.Provider.Value : session.Title;
            yield return new OpenRun("session", session.Ref.ToString(), $"{title} (an agent session; it ends with a stop: {reason ?? Unknown})",
                $"sindri://session/{Uri.EscapeDataString(session.Ref.Provider.Value)}/{Uri.EscapeDataString(session.Ref.Id.Value)}");
        }
    }

    private async ValueTask<Result<IReadOnlyList<OpenRun>>> WorkflowRuns(CancellationToken cancellationToken)
    {
        var listed = await workflows.List(includeArchived: true, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var open = new List<OpenRun>();
        foreach (var workflow in listed.Value)
        {
            var inFlight = await runs.InFlight(workflow.Id, cancellationToken).ConfigureAwait(false);
            if (inFlight.IsError)
            {
                return inFlight.Error;
            }

            open.AddRange(inFlight.Value.Where(static r => r.Status is WorkflowRunStatus.Running or WorkflowRunStatus.Waiting).Select(r => Run(workflow, r)));
        }

        return open;
    }

    private static OpenRun Run(WorkflowRecord workflow, WorkflowRun run) =>
        new("workflow-run", run.Id.Value,
            string.Create(CultureInfo.InvariantCulture, $"{workflow.Name} (run {run.Id.Occurrence}, {(run.Status == WorkflowRunStatus.Waiting ? "waiting" : "running")})"),
            $"sindri://workflow/{workflow.Slug.Value}/runs/{Uri.EscapeDataString(run.Id.Value)}");

    private static OpenRun Job(JobRow job) =>
        new("job", job.Id.Value, job.Repo is { } repo ? $"{job.Kind.Value} of {repo.Value} (a job)" : $"{job.Kind.Value} (a job)", $"sindri://job/{Uri.EscapeDataString(job.Id.Value)}");
}

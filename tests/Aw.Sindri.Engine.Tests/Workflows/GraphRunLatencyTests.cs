using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Infrastructure.Workflows.DevServer;
using Aw.Sindri.Infrastructure.Workflows.Graphs;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.Logging.Abstractions;
using Temporalio.Client;
using Temporalio.Worker;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>
/// A manual -> notify run on the real stack: a real 'temporal server start-dev', the SQLite run store, workflow store and ledger on a temp file, the system clock (#3685).
/// Every activity of a run is one round trip to that server, so this is the check that a run with no work in it is not slow. Heavy: it starts the dev server.
/// The round trips of a run are counted from its Temporal history and checked at any load. The time budget says something only on a calm computer (#6367):
/// with more work than processors, a miss names the load and each step's wait and run time, and the check is skipped instead of failed.
/// </summary>
[Lane(TestLane.Heavy)]
public sealed class GraphRunLatencyTests : IDisposable
{
    private const int Runs = 10;

    // what one manual -> notify run costs, whatever the load: the least over the runs, so one retried task doesn't count
    private const int WorkflowTasks = 3;
    private const int Activities = 2;

    // why: above one runnable task per processor a run waits for its turn, and its time says how busy the computer is, not how slow the code is
    private const double BusyLoadPerCore = 1.0;
    private static readonly TimeSpan _budget = TimeSpan.FromMilliseconds(1000);
    private readonly TempHome _home = new();

    public void Dispose() => _home.Dispose();

    [Fact(Timeout = 180_000)]
    public async Task A_manual_to_notify_run_ends_in_under_a_second_at_p95_on_the_dev_server()
    {
        var ct = TestContext.Current.CancellationToken;
        var server = new DevServerTemporal(new TemporalSettings(_home.Path, PinnedTemporal.Path()), new TemporalDevServer(ChildEnvironment.Start));
        var endpoint = (await server.Ensure(ct)).Value;
        try
        {
            var before = LoadPerCore();
            var timed = await Measure(endpoint, ct);

            Assert.Equal((Activities, WorkflowTasks), (timed.Min(static t => t.Steps.Activities), timed.Min(static t => t.Steps.WorkflowTasks)));
            Judge(timed, before, LoadPerCore());
        }
        finally
        {
            _ = await server.Stop(ct);
        }
    }

    private static void Judge(List<Timed> timed, double? before, double? after)
    {
        var ordered = timed.Select(static t => t.Span).Order().ToList();
        var p95 = ordered[(int)Math.Ceiling(0.95 * ordered.Count) - 1];
        var slowest = timed.MaxBy(static t => t.Span)!;
        var said = string.Create(CultureInfo.InvariantCulture,
            $"p95 of startedAt -> endedAt was {p95.TotalMilliseconds:F0} ms over {ordered.Count} runs (budget {_budget.TotalMilliseconds:F0} ms): {string.Join(", ", timed.Select(static t => t.Span.TotalMilliseconds.ToString("F0", CultureInfo.InvariantCulture)))}. Load per processor: {Said(before)} before, {Said(after)} after. The slowest run: {slowest.Steps}");
        TestContext.Current.SendDiagnosticMessage(said);
        if (p95 < _budget)
        {
            return;
        }

        Assert.SkipWhen(before > BusyLoadPerCore || after > BusyLoadPerCore, "The computer is too busy for a time budget to say anything. " + said);
        Assert.Fail(said);
    }

    private static string Said(double? load) => load is { } known ? known.ToString("F1", CultureInfo.InvariantCulture) : "unknown";

    // The 1-minute load average over the processors of the computer, Linux only. Elsewhere it is unknown, and an unknown load excuses nothing.
    // why not Environment.ProcessorCount: the heavy wrapper sets DOTNET_PROCESSOR_COUNT=4 on a computer with more
    private static double? LoadPerCore()
    {
        if (!File.Exists("/proc/loadavg") || !File.Exists("/proc/cpuinfo"))
        {
            return null;
        }

        var load = double.Parse(File.ReadAllText("/proc/loadavg").Split(' ')[0], CultureInfo.InvariantCulture);
        var processors = File.ReadLines("/proc/cpuinfo").Count(static line => line.StartsWith("processor", StringComparison.Ordinal));
        return processors == 0 ? null : load / processors;
    }

    private async Task<List<Timed>> Measure(TemporalEndpoint endpoint, CancellationToken ct)
    {
        var clock = TimeProvider.System;
        using var database = new LedgerDatabase(new SindriSettings(_home.Path, Path.Combine(_home.Path, "profile.yaml")), clock);
        var probe = new FakeProcessProbe();
        var signal = new LedgerSignal(clock);
        var ledger = new SqliteLedger(database, signal);
        var held = new HeldLease();
        held.Hold((await new SqliteLease(database, probe, clock).Acquire(probe.Self(), ct)).Value);
        var runs = new SqliteWorkflowRunStore(database, clock);
        var workflows = new SqliteWorkflowStore(database, clock);
        var ids = new SequentialIdGenerator();
        var mirror = new GraphMirror(ledger, held, new EventFactory(EventScope.ControlPlane, clock, ids, SliceHarness.Json, new AsyncLocalCallerContextAccessor(ids)));
        var client = await TemporalClient.ConnectAsync(new TemporalClientConnectOptions($"127.0.0.1:{endpoint.Port.ToString(CultureInfo.InvariantCulture)}") { Namespace = TemporalSettings.DefaultNamespace });
        var queue = "graph-latency-test";
        var starter = new GraphRunStarter(runs, new TemporalGraphRunLauncher(_ => ValueTask.FromResult(Results.Success<ITemporalClient>(client)), queue, 0), mirror, clock, NullLogger<GraphRunStarter>.Instance);
        var registry = new GraphBlockRegistry([new ManualBlock(), new NotifyBlock(new QuietNotify())]);
        var options = new TemporalWorkerOptions(queue)
            .AddWorkflow<GraphWorkflow>()
            .AddWorkflow<GraphIterationWorkflow>()
            .AddAllActivities(new GraphRunActivities(runs, workflows, starter, mirror, new GraphRunAftermath(new GraphRunItemRepair(new SpyRunItemRepair(), NullLogger<GraphRunItemRepair>.Instance), new GraphRunBoardOutcome(new SpyBoardRunOutcomes(), NullLogger<GraphRunBoardOutcome>.Instance))))
            .AddAllActivities(new GraphBlockActivities(registry, runs, workflows));
        using var worker = new TemporalWorker(client, options);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var loop = worker.ExecuteAsync(stop.Token);
        try
        {
            return await RunAll(starter, workflows, runs, client, ct);
        }
        finally
        {
            await stop.CancelAsync();
            try
            {
                await loop;
            }
            catch (OperationCanceledException)
            {
                // the worker stopped
            }
        }
    }

    private static async Task<List<Timed>> RunAll(GraphRunStarter starter, SqliteWorkflowStore workflows, SqliteWorkflowRunStore runs, TemporalClient client, CancellationToken ct)
    {
        var id = WorkflowId.From("WF-00000000000000000000000000000001");
        var slug = WorkflowSlug.From("latency-test");
        var spec = GraphRig.Spec("unlimited",
            [GraphRig.Node("start", "manual"), GraphRig.Node("tell", "notify", config: new JsonObject { ["title"] = "done" })],
            [GraphRig.Edge("start", "tell")]);
        _ = (await workflows.Create(id, slug, spec, "owner", ct)).Value;

        var timed = new List<Timed>();
        for (var i = 0; i <= Runs; i++)   // run 0 is the warm-up: it pays the cold connect and the first workflow task
        {
            var started = (await starter.Start(new GraphStartRequest(id, slug, Revision: 1, Occurrence: i + 1, """{"kind":"manual"}""", GraphConcurrency.Unlimited), ct)).Value;
            var run = await Final(runs, started.RunId, ct);
            if (i > 0)
            {
                var history = await client.GetWorkflowHandle(started.RunId.Value).FetchHistoryAsync(new WorkflowHistoryEventFetchOptions { Rpc = new RpcOptions { CancellationToken = ct } });
                timed.Add(new Timed(run.EndedAt!.Value - run.StartedAt, GraphRunStepTimes.Of(history.Events)));
            }
        }

        return timed;
    }

    private static async Task<WorkflowRun> Final(SqliteWorkflowRunStore runs, WorkflowRunId id, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        while (true)
        {
            var run = (await runs.Get(id, limit.Token)).Value;
            if (run.Status is WorkflowRunStatus.Succeeded or WorkflowRunStatus.Failed or WorkflowRunStatus.Cancelled)
            {
                return run;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(10), limit.Token);
        }
    }

    private sealed record Timed(TimeSpan Span, GraphRunStepTimes Steps);

    // why: the notify block's own write is a ledger append the run does not wait on beyond one call; the timing is the walk's, so the port only answers
    private sealed class QuietNotify : INotifyPort
    {
        public ValueTask<Result<Unit>> Post(NotifySource source, string title, string? body, CancellationToken cancellationToken) => ValueTask.FromResult<Result<Unit>>(Unit.Value);
    }
}

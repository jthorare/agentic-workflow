using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Infrastructure.Workflows.Graphs;
using Aw.Sindri.Testing.Workflow;
using Temporalio.Client;
using Temporalio.Exceptions;
using Temporalio.Testing;
using Temporalio.Worker;
using Temporalio.Workflows;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>
/// The run's own load keeps the budget it resolved (#4550), and nothing else does: a batch of a loop reads the spec only, a store that fails fails the load (Temporal retries it), and a retried load
/// reads the kept budget back instead of today's profile.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class FrozenBudgetLoadTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<(GraphRig Rig, GraphRunActivities Activities, InMemoryFrozenRunBudgets Frozen, WorkflowRunId Run)> Setup()
    {
        var rig = await GraphRig.StartAsync();
        var (id, slug) = await rig.Define(GraphRig.Spec("unlimited", [GraphRig.Node("start", "manual")], []));
        var run = WorkflowRunId.Of(slug, 1, 99);
        _ = (await rig.Runs.Insert(new WorkflowRun(run, id, 1, "{\"kind\":\"manual\"}", WorkflowRunStatus.Queued, Outputs: null, Error: null, ItemId: null, DateTimeOffset.UnixEpoch, EndedAt: null), Token)).Value;
        var frozen = new InMemoryFrozenRunBudgets(rig.Runs);
        rig.Budgets.Tokens = 1000;
        return (rig, new GraphRunActivities(rig.Runs, rig.Workflows, queue: null!, mirror: null!, aftermath: null, new GraphRunBudget(rig.Budgets, frozen)), frozen, run);
    }

    private static Task<GraphSpec> Load(GraphRunActivities activities, WorkflowRunId run, bool keep) => new ActivityEnvironment().RunAsync(() => activities.LoadAsync(run, keep));

    [Fact]
    public async Task The_runs_own_load_keeps_the_budget_it_resolved_and_a_retry_reads_it_back()
    {
        var (rig, activities, frozen, run) = await Setup();
        await using var owned = rig;

        var first = await Load(activities, run, keep: true);
        rig.Budgets.Tokens = 5000;   // the profile changes before the load is retried
        var retried = await Load(activities, run, keep: true);

        Assert.Equal(1000L, first.Budget?.Tokens);
        Assert.Equal(1000L, retried.Budget?.Tokens);
        Assert.Equal(1000L, (await frozen.Frozen(run, Token)).Value);
    }

    [Fact]
    public async Task A_batch_of_a_loop_reads_the_spec_and_keeps_no_budget()
    {
        var (rig, activities, frozen, run) = await Setup();
        await using var owned = rig;

        _ = await Load(activities, run, keep: false);

        Assert.Null((await frozen.Frozen(run, Token)).Value);   // the parent's load decides what the run started with, not a batch that came later
    }

    [Fact]
    public async Task A_load_scheduled_with_the_run_alone_as_before_keep_existed_keeps_the_budget()
    {
        var (rig, activities, frozen, run) = await Setup();
        await using var owned = rig;
        var queue = $"old-load-{run.Value}";
        using var worker = new TemporalWorker(rig.Client, new TemporalWorkerOptions(queue).AddWorkflow<OldLoadWorkflow>().AddAllActivities(activities));

        var (tokens, payloads) = await worker.ExecuteAsync(async () =>
        {
            var handle = await rig.Client.StartWorkflowAsync((OldLoadWorkflow w) => w.RunAsync(run), new WorkflowOptions($"old-load-{run.Value}", queue));
            var loaded = await handle.GetResultAsync();
            var history = await handle.FetchHistoryAsync();
            return (loaded, history.Events.Single(static e => e.ActivityTaskScheduledEventAttributes is not null).ActivityTaskScheduledEventAttributes.Input.Payloads_.Count);
        }, Token);

        Assert.Equal(1, payloads);   // the worker got one argument, as a history recorded before 'keep' holds
        Assert.Equal(1000L, tokens);   // keep = true resolved the profile's budget into the spec; keep = false returns the spec as stored, with none
        Assert.Equal(1000L, (await frozen.Frozen(run, Token)).Value);
    }

    [Fact]
    public async Task A_budget_that_cannot_be_kept_fails_the_load_so_it_is_retried()
    {
        var (rig, activities, frozen, run) = await Setup();
        await using var owned = rig;
        frozen.Fault = SindriErrors.LedgerUnavailable.With("ledger.db: database is locked");

        var failure = await Assert.ThrowsAsync<ApplicationFailureException>(() => Load(activities, run, keep: true));

        AssertRetried(failure);
    }

    [Fact]
    public async Task A_kept_budget_that_cannot_be_read_fails_the_load_instead_of_asking_todays_profile()
    {
        var (rig, activities, frozen, run) = await Setup();
        await using var owned = rig;
        _ = await Load(activities, run, keep: true);
        rig.Budgets.Tokens = 5000;
        frozen.Fault = SindriErrors.LedgerUnavailable.With("ledger.db: database is locked");

        var failure = await Assert.ThrowsAsync<ApplicationFailureException>(() => Load(activities, run, keep: true));

        AssertRetried(failure);
    }

    // The failure Temporal retries: an application failure that is not marked non-retryable, carrying the store's code (GraphFailures.Value).
    private static void AssertRetried(ApplicationFailureException failure)
    {
        Assert.False(failure.NonRetryable);
        Assert.Equal(SindriErrors.LedgerUnavailable.Code, failure.ErrorType);
    }

    [Fact]
    public void A_step_copied_from_an_older_history_has_no_tokens()
    {
        var converter = Temporalio.Converters.DataConverter.Default.PayloadConverter;
        var payload = converter.ToPayload(new { Node = "a", Taken = Array.Empty<string>() });   // the shape recorded before GraphRestoredNode had Tokens

        var step = Assert.IsType<GraphRestoredNode>(converter.ToValue(payload, typeof(GraphRestoredNode)));

        Assert.Equal(("a", 0L), (step.Node, step.Tokens));
    }

    [Theory]
    [InlineData(-5L, 0L)]
    [InlineData(0L, 0L)]
    [InlineData(7L, 7L)]
    public void The_walk_counts_a_nodes_tokens_by_the_rule_the_rows_are_stored_and_read_by(long reported, long counted)
    {
        Assert.Equal(counted, NodeRunUsage.Counted(reported));
        Assert.Equal(counted, NodeRunUsage.Tokens(NodeRunUsage.Of(reported)));
    }

    /// <summary>
    /// Schedules 'GraphLoad' by name with the run alone: the input a workflow started before the activity had 'keep' recorded, and replays. Temporalio refuses an activity
    /// only when it gets fewer payloads than the method has required parameters and fills the missing trailing ones from their defaults, so the load runs with keep = true;
    /// an SDK bump that stops doing so turns this red (#4601).
    /// </summary>
    [Workflow("OldGraphLoad")]
    internal sealed class OldLoadWorkflow
    {
        private readonly ActivityOptions _once = new() { StartToCloseTimeout = TimeSpan.FromSeconds(30), RetryPolicy = new Temporalio.Common.RetryPolicy { MaximumAttempts = 1 } };

        /// <summary>Loads the run's spec the old way.</summary>
        /// <param name="run">The run.</param>
        /// <returns>The budget of the loaded spec; 0 when it has none.</returns>
        [WorkflowRun]
        public async Task<long> RunAsync(WorkflowRunId run)
        {
            var spec = await Workflow.ExecuteActivityAsync<GraphSpec>("GraphLoad", [run], _once).ConfigureAwait(true);
            return spec.Budget?.Tokens ?? 0L;
        }
    }
}

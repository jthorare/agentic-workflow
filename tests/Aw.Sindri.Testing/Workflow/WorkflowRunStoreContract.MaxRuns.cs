using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Aw.Sindri.Testing.Workflow;

/// <summary>Issue 6050: a 'queue' workflow with 'maxRuns' lets that many runs work at once, and a run that waits for a person's answer takes no place.</summary>
public abstract partial class WorkflowRunStoreContract
{
    /// <summary>Makes the active revision of <paramref name="workflow"/> set 'maxRuns'.</summary>
    /// <param name="store">The store under test.</param>
    /// <param name="workflow">The workflow.</param>
    /// <param name="maxRuns">The number.</param>
    /// <returns>Completes when it is set.</returns>
    protected abstract Task SetMaxRuns(IWorkflowRunStore store, WorkflowId workflow, int maxRuns);

    /// <summary>Records that a step asked a person a new question; a step that asked before now has this one as its newest.</summary>
    /// <param name="store">The store under test.</param>
    /// <param name="step">The step.</param>
    /// <param name="launch">The agent session that asked, or null for an 'ask_owner' node.</param>
    /// <returns>Completes when it is recorded.</returns>
    protected abstract Task Ask(IWorkflowRunStore store, RunStep step, string? launch);

    /// <summary>Records the answer to the step's newest question.</summary>
    /// <param name="store">The store under test.</param>
    /// <param name="step">The step.</param>
    /// <returns>Completes when it is recorded.</returns>
    protected abstract Task Answer(IWorkflowRunStore store, RunStep step);

    /// <summary>Records that the step's agent session is now <paramref name="launch"/>.</summary>
    /// <param name="store">The store under test.</param>
    /// <param name="step">The step.</param>
    /// <param name="launch">The session.</param>
    /// <returns>Completes when it is recorded.</returns>
    protected abstract Task Session(IWorkflowRunStore store, RunStep step, string launch);

    private static RunStep Step(int occurrence, string node = "fix", int item = 0) => new(Run(occurrence).Id, NodeId.From(node), item);

    private static async Task Row(IWorkflowRunStore store, RunStep step, NodeRunStatus status = NodeRunStatus.Running) =>
        _ = (await store.RecordNodeRun(new NodeRun(step.Run, step.Node, step.Item, status, Input: null, Output: null, Truncated: false, Error: null, Usage: null), Token)).Value;

    private async Task Stops(IWorkflowRunStore store, RunStep step, string? launch = null)
    {
        await Row(store, step);
        await Ask(store, step, launch);
    }

    // A queue of one place whose first run is running; the answer says whether a second run got a place.
    private async Task<IWorkflowRunStore> OnePlaceTaken()
    {
        var store = Create(new FakeTimeProvider(KnownInstants.Epoch));
        await SetMaxRuns(store, _workflow, 1);
        _ = await Queued(store, 1);
        return store;
    }

    private static async Task<GraphStartKind> Queued(IWorkflowRunStore store, int occurrence) =>
        (await store.Admit(Run(occurrence), GraphConcurrency.Queue, Token)).Value;

    private static async Task<WorkflowRunId?> Promoted(IWorkflowRunStore store) =>
        (await store.PromoteOldestQueued(_workflow, Token)).Value?.Id;

    private static async Task End(IWorkflowRunStore store, int occurrence) =>
        _ = (await store.SetStatus(Run(occurrence).Id, WorkflowRunStatus.Succeeded, outputs: null, error: null, Token)).Value;

    /// <summary>With 'maxRuns' 2, two runs start and the third waits.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_queue_with_max_runs_starts_that_many_and_queues_the_rest()
    {
        var store = Create(new FakeTimeProvider(KnownInstants.Epoch));
        await SetMaxRuns(store, _workflow, 2);

        Expect.Equal(GraphStartKind.Started, await Queued(store, 1));
        Expect.Equal(GraphStartKind.Started, await Queued(store, 2));
        Expect.Equal(GraphStartKind.Queued, await Queued(store, 3));
    }

    /// <summary>The count and the insert are one step: 20 triggers racing for 2 places start exactly two.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Twenty_admits_racing_for_two_places_start_exactly_two()
    {
        var store = Create(new FakeTimeProvider(KnownInstants.Epoch));
        await SetMaxRuns(store, _workflow, 2);

        var results = await Task.WhenAll(Enumerable.Range(1, 20).Select(n => Task.Run(async () => await store.Admit(Run(n), GraphConcurrency.Queue, Token), Token)));

        Expect.Equal(2, results.Count(static r => r.IsSuccess && r.Value == GraphStartKind.Started));
        Expect.Equal(18, results.Count(static r => r.IsSuccess && r.Value == GraphStartKind.Queued));
    }

    /// <summary>An ended run frees one place: the oldest queued run takes it, and only that one.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task An_ended_run_lets_the_oldest_queued_run_take_its_place()
    {
        var store = Create(new FakeTimeProvider(KnownInstants.Epoch));
        await SetMaxRuns(store, _workflow, 2);
        foreach (var n in Enumerable.Range(1, 4))
        {
            _ = await Queued(store, n);
        }

        Expect.Equal(expected: null, await Promoted(store));
        await End(store, 1);

        Expect.Equal(Run(3).Id, await Promoted(store));
        Expect.Equal(expected: null, await Promoted(store));
    }

    /// <summary>A run that waits for a person takes no place: a new trigger starts and a queued run is promoted.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task With_max_runs_a_run_waiting_for_an_answer_takes_no_place()
    {
        var store = Create(new FakeTimeProvider(KnownInstants.Epoch));
        await SetMaxRuns(store, _workflow, 1);
        _ = await Queued(store, 1);
        _ = await Queued(store, 2);

        await Stops(store, Step(1));

        Expect.Equal(Run(2).Id, await Promoted(store));
    }

    /// <summary>An answered run goes on even when its place was taken; no queued run starts until the number is under the limit again.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task An_answered_run_counts_again_and_holds_the_queue_until_the_limit_allows()
    {
        var store = Create(new FakeTimeProvider(KnownInstants.Epoch));
        await SetMaxRuns(store, _workflow, 1);
        _ = await Queued(store, 1);
        await Stops(store, Step(1));
        Expect.Equal(GraphStartKind.Started, await Queued(store, 2));
        _ = await Queued(store, 3);

        await Answer(store, Step(1));
        await End(store, 2);

        Expect.Equal(expected: null, await Promoted(store));
        await End(store, 1);
        Expect.Equal(Run(3).Id, await Promoted(store));
    }

    /// <summary>A queue without 'maxRuns' is as before: a run that waits for a person still holds the queue.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Without_max_runs_a_run_waiting_for_an_answer_holds_the_queue()
    {
        var store = Create(new FakeTimeProvider(KnownInstants.Epoch));
        _ = await Queued(store, 1);
        _ = await Queued(store, 2);

        await Stops(store, Step(1));

        Expect.Equal(expected: null, await Promoted(store));
    }

    /// <summary>Only the newest question of a step counts: once the rewritten question is answered, the agent works again and holds its place.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task An_older_question_left_unanswered_does_not_free_the_place()
    {
        var store = await OnePlaceTaken();
        await Stops(store, Step(1));
        await Ask(store, Step(1), launch: null);
        await Answer(store, Step(1));

        Expect.Equal(GraphStartKind.Queued, await Queued(store, 2));
    }

    /// <summary>A question frees the place only while the session that asked it is the step's session.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_question_of_a_session_that_was_replaced_does_not_free_the_place()
    {
        var store = await OnePlaceTaken();
        await Session(store, Step(1), "LCH-1");
        await Stops(store, Step(1), "LCH-1");
        Expect.Equal(GraphStartKind.Started, await Queued(store, 2));
        await End(store, 2);

        await Session(store, Step(1), "LCH-2");

        Expect.Equal(GraphStartKind.Queued, await Queued(store, 3));
    }

    /// <summary>A run that asks on one branch while another branch works holds its place until that branch ends.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_question_beside_a_working_step_does_not_free_the_place()
    {
        var store = await OnePlaceTaken();
        await Row(store, Step(1, "build"));
        await Stops(store, Step(1));

        Expect.Equal(GraphStartKind.Queued, await Queued(store, 2));
        Expect.Equal(expected: null, await Promoted(store));

        await Row(store, Step(1, "build"), NodeRunStatus.Succeeded);

        Expect.Equal(Run(2).Id, await Promoted(store));
    }

    /// <summary>Loop items are steps of their own: one item's question does not free the place while another item works.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_question_of_one_loop_item_does_not_free_the_place_while_another_works()
    {
        var store = await OnePlaceTaken();
        await Stops(store, Step(1, item: 1));
        await Row(store, Step(1, item: 11));

        Expect.Equal(GraphStartKind.Queued, await Queued(store, 2));
    }
}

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

    /// <summary>Records that a step of <paramref name="run"/> asked a person and has no answer.</summary>
    /// <param name="store">The store under test.</param>
    /// <param name="run">The run.</param>
    /// <returns>Completes when it is recorded.</returns>
    protected abstract Task Ask(IWorkflowRunStore store, WorkflowRunId run);

    /// <summary>Records the answer to the question <see cref="Ask"/> asked.</summary>
    /// <param name="store">The store under test.</param>
    /// <param name="run">The run.</param>
    /// <returns>Completes when it is recorded.</returns>
    protected abstract Task Answer(IWorkflowRunStore store, WorkflowRunId run);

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

        await Ask(store, Run(1).Id);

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
        await Ask(store, Run(1).Id);
        Expect.Equal(GraphStartKind.Started, await Queued(store, 2));
        _ = await Queued(store, 3);

        await Answer(store, Run(1).Id);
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

        await Ask(store, Run(1).Id);

        Expect.Equal(expected: null, await Promoted(store));
    }
}

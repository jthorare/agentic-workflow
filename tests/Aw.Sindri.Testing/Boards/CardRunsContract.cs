using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Xunit;

namespace Aw.Sindri.Testing.Boards;

/// <summary>
/// The contract every <see cref="ICardRuns"/> honours (boards spec REQ-9): a card's active runs are the runs in flight whose trigger names it, a cancelled queued run is not
/// active any more, a run that ended is as good as cancelled, and a run nobody recorded is an error.
/// </summary>
public abstract class CardRunsContract
{
    /// <summary>The card the cases cancel for.</summary>
    protected static BoardCardId Card { get; } = BoardCardId.From("card-a");

    /// <summary>Another card, whose runs stay.</summary>
    protected static BoardCardId Other { get; } = BoardCardId.From("card-b");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>The trigger of a run bound to <paramref name="card"/>.</summary>
    /// <param name="card">The card, or null for a run bound to none.</param>
    /// <returns>The trigger as JSON.</returns>
    protected static string Trigger(BoardCardId? card) =>
        card is { } bound ? "{\"kind\":\"manual\",\"payload\":{\"cardId\":\"" + bound.Value + "\"},\"by\":\"owner\"}" : "{\"kind\":\"manual\",\"payload\":null,\"by\":\"owner\"}";

    /// <summary>A fresh port over no runs.</summary>
    /// <returns>The port.</returns>
    protected abstract ValueTask<ICardRuns> Create();

    /// <summary>Records a run where the port from <see cref="Create"/> reads it.</summary>
    /// <param name="occurrence">The run's number; each case uses a number once.</param>
    /// <param name="card">The card its trigger names, or null for none.</param>
    /// <param name="status">Its status.</param>
    /// <returns>The run.</returns>
    protected abstract ValueTask<WorkflowRun> Record(int occurrence, BoardCardId? card, WorkflowRunStatus status);

    /// <summary>Queued, running and waiting runs of the card are active; another card's, a run bound to no card and an ended run are not.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task The_active_runs_of_a_card_are_its_runs_in_flight_and_no_other()
    {
        var runs = await Create();
        var queued = await Record(1, Card, WorkflowRunStatus.Queued);
        var running = await Record(2, Card, WorkflowRunStatus.Running);
        var waiting = await Record(3, Card, WorkflowRunStatus.Waiting);
        _ = await Record(4, Card, WorkflowRunStatus.Succeeded);
        _ = await Record(5, Other, WorkflowRunStatus.Running);
        _ = await Record(6, card: null, WorkflowRunStatus.Running);

        var active = (await runs.Active(Card, Token)).Value;

        Expect.Sequence(new[] { queued.Id.Value, running.Id.Value, waiting.Id.Value }.Order(StringComparer.Ordinal), active.Select(static r => r.Id.Value).Order(StringComparer.Ordinal));
    }

    /// <summary>A queued run has no workflow to wait for: once cancelled it is gone from the card's active runs.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_cancelled_queued_run_is_not_active_any_more()
    {
        var runs = await Create();
        var queued = await Record(1, Card, WorkflowRunStatus.Queued);

        var cancelled = await runs.Cancel(queued.Id, "owner", Token);

        Expect.True(cancelled.IsSuccess);
        Expect.Equal(0, (await runs.Active(Card, Token)).Value.Count);
    }

    /// <summary>A run that ended between the read and the cancel needs nothing more.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Cancelling_a_run_that_already_ended_succeeds()
    {
        var runs = await Create();
        var ended = await Record(1, Card, WorkflowRunStatus.Succeeded);

        Expect.True((await runs.Cancel(ended.Id, "owner", Token)).IsSuccess);
    }

    /// <summary>A run nobody recorded can't be cancelled.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Cancelling_an_unknown_run_is_snd_graph_101()
    {
        var runs = await Create();
        var known = await Record(1, Card, WorkflowRunStatus.Running);

        var missing = await runs.Cancel(WorkflowRunId.From(known.Id.Value + "9"), "owner", Token);

        Expect.True(missing.IsError);
        Expect.Equal(SindriErrors.GraphRunNotFound.Code, missing.Error.Code);
    }

    /// <summary>Cancelling only a waiting run cancels it and leaves a started one running.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Cancelling_only_a_waiting_run_leaves_a_started_one_running()
    {
        var runs = await Create();
        var started = await Record(11, Card, WorkflowRunStatus.Running);
        var waiting = await Record(12, Card, WorkflowRunStatus.Queued);

        Expect.True((await runs.CancelQueued(started.Id, "owner", Token)).IsSuccess);
        Expect.True((await runs.CancelQueued(waiting.Id, "owner", Token)).IsSuccess);

        Expect.Equal(started.Id.Value, string.Join(',', (await runs.Active(Card, Token)).Value.Select(static r => r.Id.Value)));
    }
}

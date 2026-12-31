using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Cancellation while <see cref="GraphRunStarter"/> awaits <see cref="ICardAutomationGate.Automated"/> for a promoted queued run returns the run to
/// <see cref="WorkflowRunStatus.Queued"/> instead of stranding it in <see cref="WorkflowRunStatus.Running"/>.
/// </summary>
public sealed class CardGatePromotedCancelTests
{
    private static readonly WorkflowId _workflow = WorkflowId.From("WF-00000000000000000000000000000001");
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("board-plan-build");
    private static readonly BoardId _board = BoardId.From("brd-work");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task Cancelling_while_waiting_in_card_gate_requeues_the_promoted_run_so_a_later_pass_launches_it()
    {
        var harness = new SliceHarness();
        _ = await harness.HoldLease();
        var mirror = new GraphMirror(harness.Store, harness.Held, harness.Events);
        var runs = new InMemoryWorkflowRunStore(harness.Clock);
        var launcher = new FakeGraphRunLauncher();
        var card = BoardCardId.From("crd_promoted_cancel");
        var queued = QueuedRun(card, harness.Clock.GetUtcNow());
        _ = (await runs.Insert(queued, Token)).Value;

        var blocking = new BlockingCardGate();
        using var starter = new GraphRunStarter(runs, launcher, mirror, harness.Clock, NullLogger<GraphRunStarter>.Instance, blocking);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var promoting = starter.StartNextQueued(_workflow, cancel.Token).AsTask();
        await blocking.Entered.WaitAsync(Token);
        var whileBlocked = (await runs.Get(queued.Id, Token)).Value.Status;
        await cancel.CancelAsync();

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => promoting);
        var afterCancel = (await runs.Get(queued.Id, Token)).Value.Status;
        var stranded = (await starter.RunningNotLaunching(Token)).Value;

        using var recovered = new GraphRunStarter(runs, launcher, mirror, harness.Clock, NullLogger<GraphRunStarter>.Instance, HealthyGate(card, harness.Clock.GetUtcNow()));
        var resumed = await recovered.StartNextQueued(_workflow, Token);

        Assert.Equal(WorkflowRunStatus.Running, whileBlocked);
        Assert.Equal(WorkflowRunStatus.Queued, afterCancel);
        Assert.Empty(stranded);
        Assert.Equal(queued.Id, resumed.Value);
        Assert.Equal(queued.Id, Assert.Single(launcher.Launched).Id);
        Assert.Equal(WorkflowRunStatus.Running, (await runs.Get(queued.Id, Token)).Value.Status);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("todo", true)]
    [InlineData("Doing", false)]
    public async Task A_waiting_run_is_worked_only_while_its_card_is_still_in_the_column(string enteredColumn, bool starts)
    {
        var harness = new SliceHarness();
        _ = await harness.HoldLease();
        var runs = new InMemoryWorkflowRunStore(harness.Clock);
        var launcher = new FakeGraphRunLauncher();
        var card = BoardCardId.From("crd_left_column");
        var trigger = "{\"kind\":\"board_binding\",\"event\":\"enter\",\"column\":\"" + enteredColumn + "\",\"cardId\":\"" + card.Value + "\",\"payload\":{\"cardId\":\"" + card.Value + "\"}}";
        var queued = QueuedRun(card, harness.Clock.GetUtcNow()) with { Trigger = trigger };
        _ = (await runs.Insert(queued, Token)).Value;
        using var starter = new GraphRunStarter(runs, launcher, new GraphMirror(harness.Store, harness.Held, harness.Events), harness.Clock, NullLogger<GraphRunStarter>.Instance, HealthyGate(card, harness.Clock.GetUtcNow()));

        _ = (await starter.StartNextQueued(_workflow, Token)).Value;

        Assert.Equal(starts ? 1 : 0, launcher.Launched.Count);
        Assert.Equal(starts ? WorkflowRunStatus.Running : WorkflowRunStatus.Cancelled, (await runs.Get(queued.Id, Token)).Value.Status);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_archived_card_s_waiting_run_is_not_worked_and_the_next_in_line_starts()
    {
        var harness = new SliceHarness();
        _ = await harness.HoldLease();
        var runs = new InMemoryWorkflowRunStore(harness.Clock);
        var launcher = new FakeGraphRunLauncher();
        var at = harness.Clock.GetUtcNow();
        var gate = new FakeCardAutomationGate();
        var waiting = new List<WorkflowRun>();
        foreach (var (occurrence, name, archived) in new[] { (1, "crd_archived", true), (2, "crd_next", false) })
        {
            var card = BoardCardId.From(name);
            gate.Put(new BoardCardRow(card, _board, "todo", "Card", IssueKey: null, PrimaryPr: null, HandsOff: false, Version: 1, at) { Archived = archived });
            var trigger = "{\"kind\":\"board_binding\",\"event\":\"enter\",\"column\":\"todo\",\"cardId\":\"" + name + "\",\"payload\":{\"cardId\":\"" + name + "\"}}";
            var run = QueuedRun(card, at.AddSeconds(occurrence)) with { Id = WorkflowRunId.Of(_slug, 1, occurrence), Trigger = trigger };
            waiting.Add((await runs.Insert(run, Token)).Value);
        }

        using var starter = new GraphRunStarter(runs, launcher, new GraphMirror(harness.Store, harness.Held, harness.Events), harness.Clock, NullLogger<GraphRunStarter>.Instance, gate);

        _ = (await starter.StartNextQueued(_workflow, Token)).Value;

        Assert.Equal(waiting[1].Id, Assert.Single(launcher.Launched).Id);
        Assert.Equal(WorkflowRunStatus.Cancelled, (await runs.Get(waiting[0].Id, Token)).Value.Status);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_waiting_run_of_a_paused_rule_is_not_worked(bool paused)
    {
        var harness = new SliceHarness();
        _ = await harness.HoldLease();
        var runs = new InMemoryWorkflowRunStore(harness.Clock);
        var launcher = new FakeGraphRunLauncher();
        var card = BoardCardId.From("crd_paused_rule");
        var trigger = "{\"kind\":\"board_binding\",\"bindingId\":\"bnd_1\",\"event\":\"enter\",\"column\":\"todo\",\"cardId\":\"" + card.Value + "\",\"payload\":{\"cardId\":\"" + card.Value + "\"}}";
        var queued = QueuedRun(card, harness.Clock.GetUtcNow()) with { Trigger = trigger };
        _ = (await runs.Insert(queued, Token)).Value;
        using var starter = new GraphRunStarter(runs, launcher, new GraphMirror(harness.Store, harness.Held, harness.Events), harness.Clock, NullLogger<GraphRunStarter>.Instance, HealthyGate(card, harness.Clock.GetUtcNow()), new Rule(paused));

        _ = (await starter.StartNextQueued(_workflow, Token)).Value;

        Assert.Equal(paused ? 0 : 1, launcher.Launched.Count);
    }

    private sealed class Rule(bool stopped) : IColumnRuleState
    {
        public ValueTask<Result<bool>> Refuse(WorkflowRun run, CancellationToken cancellationToken) => ValueTask.FromResult<Result<bool>>(stopped);
    }

    private static WorkflowRun QueuedRun(BoardCardId card, DateTimeOffset startedAt) =>
        new(WorkflowRunId.Of(_slug, 1, 1), _workflow, 1, CardGateRig.Trigger(card), WorkflowRunStatus.Queued, Outputs: null, Error: null, ItemId: null, startedAt, EndedAt: null);

    private static FakeCardAutomationGate HealthyGate(BoardCardId card, DateTimeOffset updatedAt)
    {
        var gate = new FakeCardAutomationGate();
        gate.Put(new BoardCardRow(card, _board, "todo", "Card", IssueKey: null, PrimaryPr: null, HandsOff: false, Version: 1, updatedAt));
        return gate;
    }

    private sealed class BlockingCardGate : ICardAutomationGate
    {
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Entered => _entered.Task;

        public async ValueTask<Result<T>> Automated<T>(BoardCardId card, Func<BoardCardRow, CancellationToken, ValueTask<Result<T>>> act, CancellationToken cancellationToken)
        {
            _ = _entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("Unreachable: Task.Delay(Timeout.Infinite) only ends on cancellation.");
        }

        public ValueTask<Result<T>> Owner<T>(BoardCardId card, Func<CancellationToken, ValueTask<Result<T>>> write, CancellationToken cancellationToken) =>
            throw new NotSupportedException("BlockingCardGate only exercises Automated.");
    }
}

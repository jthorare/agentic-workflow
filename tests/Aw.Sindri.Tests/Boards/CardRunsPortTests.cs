using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features;
using Aw.Sindri.Features.CancelWorkflowRun;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The card-runs port over the run rows and the real cancel slice honours the contract (boards spec REQ-9): a card's runs are found by their trigger, with no table of their own.</summary>
[Lane(TestLane.Unit)]
public sealed class CardRunsPortTests : CardRunsContract
{
    private static readonly WorkflowId _workflow = WorkflowId.From("WF-00000000000000000000000000000001");
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("board-plan-build");

    private readonly SliceHarness _h = new();
    private InMemoryWorkflowRunStore? _runs;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    protected override async ValueTask<ICardRuns> Create()
    {
        _ = await _h.HoldLease();
        _runs = new InMemoryWorkflowRunStore(_h.Clock);
        return new CardRunsPort(_runs, new CancelWorkflowRunService(_runs, new FakeGraphRunCanceller(), _h.Store, _h.Held, _h.Events));
    }

    protected override async ValueTask<WorkflowRun> Record(int occurrence, BoardCardId? card, WorkflowRunStatus status)
    {
        // why: the contract records only after Create
        var runs = _runs!;
        var run = new WorkflowRun(WorkflowRunId.Of(_slug, 1, occurrence), _workflow, 1, Trigger(card), status, Outputs: null, Error: null, ItemId: null, _h.Clock.GetUtcNow(), EndedAt: null);
        return (await runs.Insert(run, Token)).Value;
    }

    /// <summary>Active finds a card's runs across multiple workflows in one InFlight read, with no workflow store.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Active_finds_runs_across_multiple_workflows_without_listing_workflows()
    {
        var port = await Create();
        var first = await Record(1, Card, WorkflowRunStatus.Running);
        var otherWorkflow = WorkflowId.From("WF-00000000000000000000000000000002");
        var second = new WorkflowRun(
            WorkflowRunId.Of(WorkflowSlug.From("board-ship"), 1, 1),
            otherWorkflow,
            1,
            Trigger(Card),
            WorkflowRunStatus.Queued,
            Outputs: null,
            Error: null,
            ItemId: null,
            _h.Clock.GetUtcNow().AddSeconds(1),
            EndedAt: null);
        // why: Create always sets _runs before returning
        _ = (await _runs!.Insert(second, Token)).Value;

        var active = (await port.Active(Card, Token)).Value;

        Assert.Equal([first.Id, second.Id], active.Select(static r => r.Id));
    }
}

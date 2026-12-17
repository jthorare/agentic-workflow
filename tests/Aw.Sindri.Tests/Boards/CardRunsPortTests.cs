using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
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
        var workflows = new InMemoryWorkflowStore(_h.Clock);
        var spec = new GraphSpec(Version: 1, Name: "Board plan", Description: null, Concurrency: "unlimited", Resources: null,
            Nodes: [new GraphNode(NodeId.From("start"), "manual", Title: null, [])], Edges: []);
        _ = (await workflows.Create(_workflow, _slug, spec, "owner", Token)).Value;
        _runs = new InMemoryWorkflowRunStore(_h.Clock);
        return new CardRunsPort(workflows, _runs, new CancelWorkflowRunService(_runs, new FakeGraphRunCanceller(), _h.Store, _h.Held, _h.Events));
    }

    protected override async ValueTask<WorkflowRun> Record(int occurrence, BoardCardId? card, WorkflowRunStatus status)
    {
        // why: the contract records only after Create
        var runs = _runs!;
        var run = new WorkflowRun(WorkflowRunId.Of(_slug, 1, occurrence), _workflow, 1, Trigger(card), status, Outputs: null, Error: null, ItemId: null, _h.Clock.GetUtcNow(), EndedAt: null);
        return (await runs.Insert(run, Token)).Value;
    }
}

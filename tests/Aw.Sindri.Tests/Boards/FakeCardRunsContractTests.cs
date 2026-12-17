using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Testing.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The fake card-runs port honours the same contract as the real one.</summary>
[Lane(TestLane.Unit)]
public sealed class FakeCardRunsContractTests : CardRunsContract
{
    private static readonly WorkflowId _workflow = WorkflowId.From("WF-00000000000000000000000000000001");
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("board-plan-build");

    private readonly FakeCardRuns _runs = new();

    protected override ValueTask<ICardRuns> Create() => ValueTask.FromResult<ICardRuns>(_runs);

    protected override ValueTask<WorkflowRun> Record(int occurrence, BoardCardId? card, WorkflowRunStatus status)
    {
        var run = new WorkflowRun(WorkflowRunId.Of(_slug, 1, occurrence), _workflow, 1, Trigger(card), status, Outputs: null, Error: null, ItemId: null, KnownInstants.Epoch, EndedAt: null);
        _runs.Add(run);
        return ValueTask.FromResult(run);
    }
}

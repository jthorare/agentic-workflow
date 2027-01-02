using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Features.Boards;

internal sealed partial class BoardBindingDispatcher
{
    // why: a card moved out and back while its run works would wait behind itself and be worked twice; only for the queue a column gets by default
    private async ValueTask<Result<bool>> OwnRunWorks(DispatchPlan plan, CancellationToken ct)
    {
        if (_cardRuns is null || plan.Revision.Spec.Concurrency is not null)
        {
            return false;
        }

        var active = await _cardRuns.Active(plan.CardId, ct).ConfigureAwait(false);
        return active.IsError
            ? active.Error
            : active.Value.Any(r => r.Status != WorkflowRunStatus.Queued && r.WorkflowId == plan.Workflow.Id
                && string.Equals(BoardRunOrigin.EnteredColumn(r.Trigger), plan.Binding.Column, StringComparison.OrdinalIgnoreCase));
    }
}

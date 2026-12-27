using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

internal sealed class ColumnRuleState(IViewReader views, ILedgerStore ledger, HeldLease held, EventFactory events) : IColumnRuleState
{
    public ValueTask<Result<bool>> Refuse(WorkflowRun run, CancellationToken cancellationToken)
    {
        _ = (views, ledger, held, events);
        return ValueTask.FromResult<Result<bool>>(false);
    }
}

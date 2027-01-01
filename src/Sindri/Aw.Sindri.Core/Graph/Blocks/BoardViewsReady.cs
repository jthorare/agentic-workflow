using Aw.Kernel;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>The wait of the blocks that read boards: the views hold everything the ledger held when the step began.</summary>
internal static class BoardViewsReady
{
    // Sample once. Waiting for a moving head can starve a busy workflow, but the projector's cached head can miss a pause.
    internal static async ValueTask<Result<Unit>> Wait(IViewReader views, ILedgerReader ledger, IProjectorStatus progress, CancellationToken cancellationToken)
    {
        var head = await ledger.Head(cancellationToken).ConfigureAwait(false);
        if (head.IsError)
        {
            return head.Error;
        }

        var reached = await progress.WaitFor(head.Value, TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false);
        if (reached.IsError)
        {
            return reached.Error;
        }

        var state = await views.State(cancellationToken).ConfigureAwait(false);
        return state.IsError ? state.Error : state.Value switch
        {
            { StalledAt: not null } => SindriErrors.ViewsStalled.With("Board views are stalled"),
            null or { Rebuilding: true } => SindriErrors.ViewsRebuilding.With("Board views are missing or rebuilding"),
            { } now when now.Cursor < head.Value => SindriErrors.ViewsBehind.With("Board views fell behind the sampled ledger head"),
            _ => Unit.Value,
        };
    }
}

using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Commands;

/// <summary>
/// The chain's innermost decorator (API spec §2.1, plan G7): a command whose catalog row has ReadsViews waits, inside the
/// gate, until the views reach the ledger head before its handler decides. While they rebuild it is SND-API-010, while
/// they stall SND-VIEW-001, both at once; still behind after 2 s, SND-API-011. The handler isn't run on any of them.
/// Commands that read no views (StopProcess, RebuildViews) pass straight through.
/// A command registered with AddUngatedCommand (create, apply-ops and replace of a workflow among them) waits here BEFORE its handler takes the gate, because the handler takes the gate itself,
/// around its write only (#3571, #4531). That is safe for those three: the workflow store reads and writes ledger.db, never views.db, so nothing they decide depends on the views, and
/// their catalog rows do not set ReadsViews. A command that does read views must stay behind the gate (AddCommand).
/// </summary>
/// <param name="inner">The handler.</param>
/// <param name="catalog">The command catalog.</param>
/// <param name="views">The projector's progress.</param>
/// <param name="ledger">The ledger, for its head.</param>
/// <typeparam name="TRequest">The command record.</typeparam>
/// <typeparam name="TResponse">What it answers.</typeparam>
internal sealed class AwaitingViews<TRequest, TResponse>(IService<TRequest, TResponse> inner, ICommandCatalog catalog, IProjectorStatus views, ILedgerStore ledger)
    : Decorated<TRequest, TResponse>(inner)
    where TRequest : notnull
{
    public override async ValueTask<Result<TResponse>> Handle(TRequest request, CancellationToken cancellationToken)
    {
        if (!ActionClassifier.Classify(catalog, request).ReadsViews)
        {
            return await Inner.Handle(request, cancellationToken).ConfigureAwait(false);
        }

        var ready = await ViewsReady.Wait(views, ledger, "the command wasn't run", cancellationToken).ConfigureAwait(false);
        return ready.IsError ? ready.Error : await Inner.Handle(request, cancellationToken).ConfigureAwait(false);
    }
}

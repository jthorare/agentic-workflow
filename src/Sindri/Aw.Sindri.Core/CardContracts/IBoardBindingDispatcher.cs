using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>Port for dispatching column-to-workflow bindings on card transitions (issue 5248).</summary>
public interface IBoardBindingDispatcher
{
    /// <summary>Dispatches matching bindings for a card transition after rechecking card version, hands-off, pause state, and pinned spec hash.</summary>
    /// <param name="transition">The card transition or explicit action.</param>
    /// <param name="cancellationToken">Cancels the dispatch.</param>
    /// <returns>The workflow runs started for this transition.</returns>
    public ValueTask<Result<IReadOnlyList<WorkflowRunId>>> DispatchTransition(BoardBindingTransition transition, CancellationToken cancellationToken = default);
}

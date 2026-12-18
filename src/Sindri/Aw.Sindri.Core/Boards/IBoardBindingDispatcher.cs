using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Boards;

/// <summary>Port for dispatching column-to-workflow bindings on card transitions and applying outcome column moves (issue 5248).</summary>
public interface IBoardBindingDispatcher
{
    /// <summary>Dispatches matching bindings for a card transition after rechecking card version, hands-off, pause state, and pinned spec hash.</summary>
    /// <param name="transition">The card transition or explicit action.</param>
    /// <param name="cancellationToken">Cancels the dispatch.</param>
    /// <returns>The workflow runs started for this transition.</returns>
    public ValueTask<Result<IReadOnlyList<WorkflowRunId>>> DispatchTransition(BoardBindingTransition transition, CancellationToken cancellationToken = default);

    /// <summary>Moves a card to its binding's outcome destination on success when the board's AutoMove setting is on and the card is not hands-off.</summary>
    /// <param name="card">The card id.</param>
    /// <param name="binding">The originating typed binding id.</param>
    /// <param name="succeeded">Whether the bound workflow run succeeded.</param>
    /// <param name="cancellationToken">Cancels the move.</param>
    /// <returns>True when the card moved; false when skipped (AutoMove off, no destination, or run failed).</returns>
    public ValueTask<Result<bool>> ApplyOutcome(BoardCardId card, BoardBindingId binding, bool succeeded, CancellationToken cancellationToken = default);
}

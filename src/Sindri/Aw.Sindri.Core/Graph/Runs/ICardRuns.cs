using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Runs;

/// <summary>The automated runs bound to a board card (port; boards spec REQ-9): which are in flight, and the cancel hands-off uses. A run is bound to the card its trigger names (<see cref="CardBoundRun"/>).</summary>
public interface ICardRuns
{
    /// <summary>The card's runs that have not ended: queued, running or waiting, of every workflow, test runs included.</summary>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The runs, oldest first per workflow; none when nothing of the card is in flight.</returns>
    public ValueTask<Result<IReadOnlyList<WorkflowRun>>> Active(BoardCardId card, CancellationToken cancellationToken);

    /// <summary>Cancels one run the way 'sindri wf cancel' does: a queued run is marked cancelled, any other is cancelled through its workflow.</summary>
    /// <param name="run">The run.</param>
    /// <param name="by">Who cancels, for the run's event: 'owner' or a service's name.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>Success, also when the run ended meanwhile; or why the cancel was not delivered.</returns>
    public ValueTask<Result<Unit>> Cancel(WorkflowRunId run, string by, CancellationToken cancellationToken);

    /// <summary>Cancels a run only while it still waits for its turn; a run that started is left running.</summary>
    /// <param name="run">The run.</param>
    /// <param name="by">Who asks.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success when the run is cancelled, has started or has ended.</returns>
    public ValueTask<Result<Unit>> CancelQueued(WorkflowRunId run, string by, CancellationToken cancellationToken);
}

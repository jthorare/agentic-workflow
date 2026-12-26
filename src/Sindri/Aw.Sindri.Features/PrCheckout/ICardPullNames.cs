using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.PrCheckout;

/// <summary>The pull requests of the card that a run is bound to.</summary>
internal interface ICardPullNames
{
    /// <summary>Lists them as 'owner/name#N'; none when the run has no card.</summary>
    /// <param name="run">The run.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The pull requests, each once.</returns>
    public ValueTask<Result<IReadOnlyList<string>>> Of(WorkflowRunId run, CancellationToken cancellationToken);
}

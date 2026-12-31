using Aw.Kernel;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>Sends the waiting messages of the cards to their agents (issue 6030).</summary>
public interface ICardWakeDelivery
{
    /// <summary>Once, before the first pass: what was being sent when the process stopped becomes uncertain.</summary>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success.</returns>
    public ValueTask<Result<Unit>> Start(CancellationToken cancellationToken);

    /// <summary>Sends at most one message per card to an agent whose turn has ended.</summary>
    /// <param name="cancellationToken">Cancels the pass.</param>
    /// <returns>Success.</returns>
    public ValueTask<Result<Unit>> Pass(CancellationToken cancellationToken);
}

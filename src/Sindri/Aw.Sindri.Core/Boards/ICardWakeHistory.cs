using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Boards;

/// <summary>Writes the card's reply history line of a delivered message (issue 6030).</summary>
public interface ICardWakeHistory
{
    /// <summary>Writes the line, once: a second call for the same reply adds nothing.</summary>
    /// <param name="wake">The delivered message.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success.</returns>
    public ValueTask<Result<Unit>> Record(CardWake wake, CancellationToken cancellationToken);

    /// <summary>Writes that the card's own agent was stopped because a workflow step needed its place (issue 6086).</summary>
    /// <param name="card">The card.</param>
    /// <param name="launch">The agent's launch.</param>
    /// <param name="run">The step's run.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success.</returns>
    public ValueTask<Result<Unit>> RecordStop(BoardCardId card, string launch, string run, CancellationToken cancellationToken);
}

using Aw.Kernel;

namespace Aw.Sindri.Core.Boards;

/// <summary>Writes the card's reply history line of a delivered message (issue 6030).</summary>
public interface ICardWakeHistory
{
    /// <summary>Writes the line, once: a second call for the same reply adds nothing.</summary>
    /// <param name="wake">The delivered message.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success.</returns>
    public ValueTask<Result<Unit>> Record(CardWake wake, CancellationToken cancellationToken);
}

using Aw.Kernel;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>The agents that cards' own session links started. Nothing puts them in the session links view.</summary>
public interface ICardLaunchNames
{
    /// <summary>Every name the running or starting agents of <paramref name="cards"/> go by: the launch's session name and the ids its launch row holds.</summary>
    /// <param name="cards">The cards.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The names, or the error of a read.</returns>
    public ValueTask<Result<IReadOnlySet<string>>> Of(IReadOnlyList<BoardCardRow> cards, CancellationToken cancellationToken);
}

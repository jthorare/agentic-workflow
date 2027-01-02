using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>The outputs that a card's skills reported and Sindri keeps with the card, such as a handoff file.</summary>
public interface ICardSkillOutputs
{
    /// <summary>One output's value.</summary>
    /// <param name="card">The card.</param>
    /// <param name="output">The output's name.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The value, or null when no skill reported it.</returns>
    public ValueTask<Result<string?>> Find(BoardCardId card, string output, CancellationToken cancellationToken);
}

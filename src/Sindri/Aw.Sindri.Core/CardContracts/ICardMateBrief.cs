using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>
/// What a card's Mate is told when it takes a message (issue 6030; docs/teams/linux/seams.md section 3). The seat, start, resume, stop and queue are not part of it.
/// </summary>
public interface ICardMateBrief
{
    /// <summary>The brief for <paramref name="card"/>'s Mate, or why it must not start.</summary>
    /// <param name="card">The card.</param>
    /// <param name="cause">What woke it.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The brief, or a refusal.</returns>
    public ValueTask<Result<CardMateBrief>> For(BoardCardId card, CardWakeCause cause, CancellationToken cancellationToken);
}

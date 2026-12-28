using Aw.Kernel;

namespace Aw.Sindri.Core.WaitingNotices;

/// <summary>The cards whose own agent asks, the same ones their board shows as "Needs you".</summary>
public interface IAskingCards
{
    /// <summary>The cards that have asked for at least <see cref="WaitingRule.Delay"/>.</summary>
    /// <param name="now">The time of the look.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The cards, or why the boards can't be read.</returns>
    public ValueTask<Result<IReadOnlyList<AskingCard>>> Due(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Every card whose agent asks now, one entry per asking session, however short it has asked.</summary>
    /// <param name="now">The time of the look.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The asking sessions with their cards, or why the boards can't be read.</returns>
    public ValueTask<Result<IReadOnlyList<AskingCard>>> All(DateTimeOffset now, CancellationToken cancellationToken);
}

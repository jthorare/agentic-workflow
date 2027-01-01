namespace Aw.Sindri.Features.Boards.WipQueue;

/// <summary>The limits a card meets; null is no limit.</summary>
/// <param name="Host">The agents that may work on the whole computer.</param>
/// <param name="Board">The agents that may work on the card's board.</param>
/// <param name="Open">The sessions that may be open on the whole computer.</param>
internal sealed record AgentWipLimits(int? Host, int? Board, int? Open)
{
    /// <summary>Whether none is set.</summary>
    internal bool None => Host is null && Board is null && Open is null;
}

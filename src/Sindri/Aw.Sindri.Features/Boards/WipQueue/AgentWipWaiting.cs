using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards.WipQueue;

/// <summary>A card that waits for a free agent slot.</summary>
/// <param name="Card">The card.</param>
/// <param name="Board">Its board.</param>
/// <param name="Column">The column it entered; a card that left it waits no more.</param>
/// <param name="BoardLimit">The board's own limit, or null.</param>
/// <param name="Since">When its line was kept: the order of the queue.</param>
/// <param name="Asked">When it last asked for a slot.</param>
internal sealed record AgentWipWaiting(BoardCardId Card, BoardId Board, string Column, int? BoardLimit, DateTimeOffset Since, DateTimeOffset Asked)
{
    /// <summary>What held it back when it last asked.</summary>
    internal AgentWipStop Stop { get; init; }

    /// <summary>What the computer was short of, for <see cref="AgentWipStop.Pressure"/>.</summary>
    internal string? Reason { get; init; }
}

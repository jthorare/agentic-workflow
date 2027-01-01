using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards.WipQueue;

/// <summary>A launch of a board card: one that runs, or one that was asked for a short while ago.</summary>
/// <param name="Card">The card.</param>
/// <param name="Board">Its board.</param>
/// <param name="RequestedAt">When the launch was asked for.</param>
/// <param name="Works">Whether it takes a slot: it starts or runs, is not idle, and its card is not finished.</param>
/// <param name="Open">Whether its session starts or runs, idle or not.</param>
internal sealed record RunningCardAgent(BoardCardId Card, BoardId Board, DateTimeOffset RequestedAt, bool Works, bool Open);

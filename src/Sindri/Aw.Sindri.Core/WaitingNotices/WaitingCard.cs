using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.WaitingNotices;

/// <summary>A card that waits for the owner, as a banner names it.</summary>
/// <param name="Card">The card.</param>
/// <param name="Title">The card's title.</param>
/// <param name="BoardId">The id of its board.</param>
/// <param name="Board">The name of its board.</param>
public sealed record WaitingCard(BoardCardId Card, string Title, BoardId BoardId, string Board);

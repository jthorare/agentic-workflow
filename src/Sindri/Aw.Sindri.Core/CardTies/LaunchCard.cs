using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.CardTies;

/// <summary>The board card a new launch names.</summary>
/// <param name="Card">The card, or null.</param>
/// <param name="Known">Whether Sindri itself knows it, so a run the agent starts sees the card's files.</param>
public sealed record LaunchCard(BoardCardId? Card, bool Known);

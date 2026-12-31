using Aw.Sindri.Core.CardContracts;

namespace Aw.Sindri.Features.Boards;

/// <summary>A written move of a card, as <see cref="CardMoveTransitions"/> reads it.</summary>
/// <param name="From">The column the card left, or null when nobody read it.</param>
/// <param name="Card">The card after the move.</param>
/// <param name="By">Who moved it.</param>
internal sealed record CardMoveMade(string? From, BoardCardRow Card, string By);

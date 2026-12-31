using Aw.Sindri.Core.CardContracts;

namespace Aw.Sindri.Features.Boards;

/// <summary>What is true of a card when its run's outcome is decided, read under the card's lock.</summary>
/// <param name="Card">The card now.</param>
/// <param name="Board">The card's board now; null when it is gone.</param>
/// <param name="Binding">The binding now; null when it is gone.</param>
/// <param name="Touched">Why a change of the card since the run started keeps it where it is (<see cref="BoardAutoMoveReasons"/>), or null when nothing moved it, flagged it or reopened it.</param>
/// <param name="History">The card's history lines.</param>
/// <param name="MaxEntries">How many times the card may enter the binding's outcome column on its own.</param>
internal sealed record BoardRunFacts(BoardCardRow Card, BoardRow? Board, BoardBindingRow? Binding, string? Touched, IReadOnlyList<BoardCardHistoryRow> History, int MaxEntries);

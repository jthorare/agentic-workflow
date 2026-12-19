using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.Boards;

/// <summary>What is true of a card when its run's outcome is decided, read under the card's lock.</summary>
/// <param name="Board">The card's board now; null when it is gone.</param>
/// <param name="Binding">The binding now; null when it was deleted.</param>
/// <param name="Card">The card now; null when it is gone.</param>
/// <param name="ChangedSince">Whether the card was moved, set hands-off or reopened after the version the run started for.</param>
internal sealed record BoardRunFacts(BoardRow? Board, BoardBindingRow? Binding, BoardCardRow? Card, bool ChangedSince);

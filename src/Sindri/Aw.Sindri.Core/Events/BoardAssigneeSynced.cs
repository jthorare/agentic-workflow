using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A complete read of the assigned issues was applied: these cards, and only these, are on the board.</summary>
/// <param name="Board">The board.</param>
/// <param name="Members">The card ids.</param>
/// <param name="Snapshot">The board's publish count with this one.</param>
public sealed record BoardAssigneeSynced(BoardId Board, IReadOnlyList<string> Members, int Snapshot);

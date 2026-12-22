using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>A settled card.</summary>
/// <param name="Card">The card.</param>
/// <param name="Column">The column it is in now.</param>
/// <param name="Removed">The ids of the worktrees this call removed; none when they were gone already.</param>
/// <param name="Changed">Whether this call moved the card; false when it was there already.</param>
public sealed record BoardSettled(BoardCardId Card, string Column, IReadOnlyList<string> Removed, bool Changed);

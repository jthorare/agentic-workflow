using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A board was archived (hidden from active views and automation) or restored.</summary>
/// <param name="Board">The board's id.</param>
/// <param name="Archived">True when archived; false when restored.</param>
public sealed record BoardArchived(BoardId Board, bool Archived = true);

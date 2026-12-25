using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>Payload of 'board.layout.updated' (issue 6105): renames a board, sets or clears its icon and/or updates its columns with optional renames so bindings and cards follow.</summary>
/// <param name="Board">The board id.</param>
/// <param name="Icon">The new icon, or null to clear when <paramref name="SetIcon"/> is true.</param>
/// <param name="SetIcon">True to apply <paramref name="Icon"/>.</param>
/// <param name="Columns">Optional new ordered column names.</param>
/// <param name="Renames">Optional map of previous column name to new column name.</param>
/// <param name="Name">The board's new name, or null to keep it.</param>
public sealed record BoardLayoutUpdated(BoardId Board, string? Icon = null, bool SetIcon = false, IReadOnlyList<string>? Columns = null, IReadOnlyDictionary<string, string>? Renames = null, string? Name = null);

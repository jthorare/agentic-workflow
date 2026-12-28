using System.Text.Json.Serialization;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>Payload of 'board.layout.updated' (issue 6105): renames a board and/or sets or clears its icon.</summary>
/// <param name="Board">The board id.</param>
/// <param name="Icon">The new icon, or null to clear when <paramref name="SetIcon"/> is true.</param>
/// <param name="SetIcon">True to apply <paramref name="Icon"/>.</param>
/// <param name="Name">The board's new name, or null to keep it.</param>
public sealed record BoardLayoutUpdated(BoardId Board, string? Icon = null, bool SetIcon = false, string? Name = null)
{
    /// <summary>Gets the column renamed by this change, or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BoardColumnRename? Column { get; init; }
}

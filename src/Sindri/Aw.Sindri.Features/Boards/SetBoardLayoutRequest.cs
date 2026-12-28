using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Features.Boards;

/// <summary>Renames a board and/or sets or clears its icon (issue 6105).</summary>
internal sealed record SetBoardLayoutRequest(string Board, string? Icon = null, bool SetIcon = false, string? Name = null) : ICommand<BoardSettingsResponse>
{
    /// <summary>Gets the column to rename, or null.</summary>
    public BoardColumnRename? Column { get; init; }
}

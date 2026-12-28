using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Renames a board and/or sets or clears its icon (issue 6105).</summary>
internal sealed record SetBoardLayoutRequest(string Board, string? Icon = null, bool SetIcon = false, string? Name = null) : ICommand<BoardSettingsResponse>;

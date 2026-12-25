using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Updates a board's name, icon and/or columns (issue 6105).</summary>
internal sealed record SetBoardLayoutRequest(string Board, string? Icon = null, bool SetIcon = false, IReadOnlyList<string>? Columns = null, IReadOnlyDictionary<string, string>? Renames = null, string? Name = null) : ICommand<BoardSettingsResponse>;

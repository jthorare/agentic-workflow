using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Updates board-level automation settings (such as `auto_move`; issue 5248).</summary>
internal sealed record SetBoardSettingsRequest(string Board, bool AutoMove) : ICommand<BoardSettingsResponse>;

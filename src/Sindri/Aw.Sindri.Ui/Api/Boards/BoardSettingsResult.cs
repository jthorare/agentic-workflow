namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>POST /sindri/boards/{board}/settings response.</summary>
internal sealed record BoardSettingsResult(BoardRowView? Board, long Sequence = 0);

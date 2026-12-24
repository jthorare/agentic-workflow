namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>POST /sindri/boards/{board}/settings body.</summary>
internal sealed record SetBoardSettingsBody(bool AutoMove);

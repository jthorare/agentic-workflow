namespace Aw.Sindri.Contracts.Boards;

/// <summary>POST /sindri/boards/{board}/settings body.</summary>
public sealed record SetBoardSettingsBody(bool AutoMove);

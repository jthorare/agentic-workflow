namespace Aw.Sindri.Contracts.Boards;

/// <summary>POST /sindri/boards/{board}/settings response.</summary>
public sealed record BoardSettingsResult(BoardRowView? Board, long Sequence = 0);

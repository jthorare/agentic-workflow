namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>Response for POST /sindri/boards/{board}/archive.</summary>
internal sealed record ArchiveBoardResult(BoardRowView? Board, long Sequence);

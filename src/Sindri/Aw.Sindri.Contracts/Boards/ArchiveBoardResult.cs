namespace Aw.Sindri.Contracts.Boards;

/// <summary>Response for POST /sindri/boards/{board}/archive.</summary>
public sealed record ArchiveBoardResult(BoardRowView? Board, long Sequence);

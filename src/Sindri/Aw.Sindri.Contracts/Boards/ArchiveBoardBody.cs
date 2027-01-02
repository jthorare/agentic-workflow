namespace Aw.Sindri.Contracts.Boards;

/// <summary>Request body for POST /sindri/boards/{board}/archive.</summary>
public sealed record ArchiveBoardBody(bool Archived = true);

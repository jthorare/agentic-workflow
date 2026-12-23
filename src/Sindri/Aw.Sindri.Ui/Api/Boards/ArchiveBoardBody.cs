namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>Request body for POST /sindri/boards/{board}/archive.</summary>
internal sealed record ArchiveBoardBody(bool Archived = true);

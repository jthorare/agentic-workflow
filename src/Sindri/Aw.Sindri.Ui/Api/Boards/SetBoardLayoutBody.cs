namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>Request body for POST /sindri/boards/{board}/layout (issue 6105).</summary>
internal sealed record SetBoardLayoutBody(string? Icon = null, bool SetIcon = false, IReadOnlyList<string>? Columns = null, IReadOnlyDictionary<string, string>? Renames = null, string? Name = null);

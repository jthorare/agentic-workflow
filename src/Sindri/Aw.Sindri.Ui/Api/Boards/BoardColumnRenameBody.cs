namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>A column's old and new name in <see cref="SetBoardLayoutBody"/> (issue 6105).</summary>
internal sealed record BoardColumnRenameBody(string From, string To);

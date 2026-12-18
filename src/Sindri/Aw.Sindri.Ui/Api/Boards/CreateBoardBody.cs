namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>The body of POST /sindri/boards: creates a board.</summary>
/// <param name="Name">The board's name.</param>
/// <param name="Repo">The GitHub repo ('owner/name'), or null for a local board.</param>
internal sealed record CreateBoardBody(string Name, string? Repo = null);

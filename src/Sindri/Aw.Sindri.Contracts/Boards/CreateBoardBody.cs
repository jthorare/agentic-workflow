namespace Aw.Sindri.Contracts.Boards;

/// <summary>The body of POST /sindri/boards: creates a board.</summary>
/// <param name="Name">The board's name.</param>
/// <param name="Repo">The GitHub repo ('owner/name'), or null for a local board.</param>
/// <param name="ProjectKey">Optional Linear project key ('linear:project/&lt;id&gt;' or 'prj_...') to pull Linear issues from.</param>
/// <param name="AssignedToMe">True makes the board that holds the Linear issues assigned to you.</param>
/// <param name="Columns">The column names, left to right, or null for the default columns.</param>
public sealed record CreateBoardBody(
    string Name,
    string? Repo = null,
    string? ProjectKey = null,
    bool AssignedToMe = false,
    IReadOnlyList<string>? Columns = null);

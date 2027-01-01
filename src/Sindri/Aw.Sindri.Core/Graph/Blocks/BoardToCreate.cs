namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>What a 'board_create' node asks <see cref="IBoardWritePort"/> to create.</summary>
/// <param name="Name">The board name, 1 to 80 characters on one line.</param>
/// <param name="Repo">Optional profile repo name or 'owner/name' to filter the board's open PRs.</param>
/// <param name="ProjectKey">Optional Linear project key ('linear:project/&lt;id&gt;' or attached 'prj_...') to sync issues from.</param>
/// <param name="Columns">Optional column names, left to right: 2 to 12, none twice; null for the default columns.</param>
public sealed record BoardToCreate(string Name, string? Repo = null, string? ProjectKey = null, IReadOnlyList<string>? Columns = null);

using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Boards;

/// <summary>A board (boards spec, views.db 0018 'view_boards'), keyed by its id, folded from 'board.created'.</summary>
/// <param name="Id">The board's id.</param>
/// <param name="Name">The board's name.</param>
/// <param name="Columns">The column names, left to right.</param>
/// <param name="Repo">The repo (owner/name) the board's open-PR radar reads; null reads every synced repo.</param>
/// <param name="CreatedAt">When it was created.</param>
/// <param name="AutoMove">Whether bound workflows may automatically move cards to their outcome destination (issue 5248); false by default so existing boards stay unchanged.</param>
/// <param name="ProjectKey">Optional Linear project key ('linear:project/&lt;id&gt;') whose issues sync onto this board (issue 5524); null for manual boards.</param>
/// <param name="Archived">Whether the board has been archived (hidden from active views and background automation; keeps default repo boards from being recreated).</param>
public sealed record BoardRow(BoardId Id, string Name, IReadOnlyList<string> Columns, string? Repo, DateTimeOffset CreatedAt, bool AutoMove = false, string? ProjectKey = null, bool Archived = false);

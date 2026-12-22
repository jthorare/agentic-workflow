using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A board was created.</summary>
/// <param name="Board">Its id.</param>
/// <param name="Name">Its name.</param>
/// <param name="Columns">Its column names, left to right.</param>
/// <param name="Repo">The repo (owner/name) its open-PR radar reads, or null for every synced repo.</param>
/// <param name="Assignee">The Linear user a new assigned-to-me board follows.</param>
/// <param name="ProjectKey">Optional Linear project key ('linear:project/&lt;id&gt;') whose issues sync onto this board.</param>
public sealed record BoardCreated(BoardId Board, string Name, IReadOnlyList<string> Columns, string? Repo, string? ProjectKey = null, Boards.BoardAssignee? Assignee = null);

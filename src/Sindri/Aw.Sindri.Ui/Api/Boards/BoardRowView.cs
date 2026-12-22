namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>One board.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Name">Its name.</param>
/// <param name="Columns">The column names, left to right.</param>
/// <param name="Repo">The repo (owner/name) its open-PR radar reads; null for every synced repo.</param>
/// <param name="ProjectKey">Optional Linear project key ('linear:project/&lt;id&gt;') whose issues sync onto this board; null for manual boards.</param>
/// <param name="AutoMove">True when bound workflows may automatically move cards on success.</param>
/// <param name="Assignee">The Linear user whose open assigned issues sync onto this board; null for other boards.</param>
/// <param name="SyncedAt">When the members were last published; null before the first completed sync.</param>
internal sealed record BoardRowView(string Id, string Name, IReadOnlyList<string>? Columns, string? Repo = null, string? ProjectKey = null, bool AutoMove = false, BoardAssigneeView? Assignee = null, DateTimeOffset? SyncedAt = null);

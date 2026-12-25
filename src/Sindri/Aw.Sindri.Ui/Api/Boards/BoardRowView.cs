namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>One board.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Name">Its name.</param>
/// <param name="Columns">The column names, left to right.</param>
/// <param name="Repo">The repo (owner/name) its open-PR radar reads; null for every synced repo.</param>
/// <param name="ProjectKey">Optional Linear project key ('linear:project/&lt;id&gt;') whose issues sync onto this board; null for manual boards.</param>
/// <param name="AutoMove">True when bound workflows may automatically move cards on success.</param>
/// <param name="Assignee">The person whose issues an "Assigned to me" board holds; null otherwise.</param>
/// <param name="SyncedAt">When that board last synced, or null.</param>
/// <param name="Icon">The board's optional icon, or null.</param>
internal sealed record BoardRowView(string Id, string Name, IReadOnlyList<string>? Columns, string? Repo = null, string? ProjectKey = null, bool AutoMove = false, BoardAssigneeView? Assignee = null, DateTimeOffset? SyncedAt = null, string? Icon = null);

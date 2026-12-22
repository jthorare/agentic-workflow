namespace Aw.Context.Core.Linear;

/// <summary>The open issues assigned to the key's user, read complete.</summary>
/// <param name="WorkspaceId">The workspace's stable id.</param>
/// <param name="ViewerId">The user's stable id (never the display name).</param>
/// <param name="WorkspaceKey">The workspace's URL key, for display.</param>
/// <param name="Issues">The issues, one per id.</param>
public sealed record LinearAssignmentSet(string WorkspaceId, string ViewerId, string WorkspaceKey, IReadOnlyList<LinearAssignedIssue> Issues);

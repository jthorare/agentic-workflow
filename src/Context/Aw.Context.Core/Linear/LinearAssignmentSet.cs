using Aw.Context.Core.Sources;

namespace Aw.Context.Core.Linear;

/// <summary>The open issues assigned to the key's user, read complete.</summary>
/// <param name="Workspace">The workspace's stable id.</param>
/// <param name="Viewer">The user's stable id (never the display name).</param>
/// <param name="WorkspaceKey">The workspace's URL key, for display.</param>
/// <param name="Issues">The issues, one per id.</param>
public sealed record LinearAssignmentSet(ExternalId Workspace, ExternalId Viewer, string WorkspaceKey, IReadOnlyList<LinearAssignedIssue> Issues);

namespace Aw.Context.Infrastructure.Linear;

/// <summary>The data of the AssignedIssues operation.</summary>
/// <param name="Organization">The workspace.</param>
/// <param name="Viewer">The user the key belongs to, with a page of their issues.</param>
internal sealed record LinearAssignedData(LinearAssignedWorkspace Organization, LinearAssignedViewer Viewer);

namespace Aw.Context.Infrastructure.Linear;

/// <summary>The viewer of the AssignedIssues operation.</summary>
/// <param name="Id">The user's stable id.</param>
/// <param name="AssignedIssues">A page of the issues assigned to them.</param>
internal sealed record LinearAssignedViewer(string Id, LinearAssignedPage AssignedIssues);

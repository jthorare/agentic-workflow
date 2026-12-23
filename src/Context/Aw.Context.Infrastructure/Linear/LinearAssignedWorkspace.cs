namespace Aw.Context.Infrastructure.Linear;

/// <summary>The workspace of the AssignedIssues operation.</summary>
/// <param name="Id">Its stable id.</param>
/// <param name="UrlKey">Its URL key.</param>
internal sealed record LinearAssignedWorkspace(string Id, string UrlKey);

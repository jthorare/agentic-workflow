namespace Aw.Context.Infrastructure.Linear;

/// <summary>A page of assigned issues.</summary>
/// <param name="Nodes">The issues.</param>
/// <param name="PageInfo">The paging.</param>
internal sealed record LinearAssignedPage(IReadOnlyList<LinearAssignedNode> Nodes, LinearPageInfo PageInfo);

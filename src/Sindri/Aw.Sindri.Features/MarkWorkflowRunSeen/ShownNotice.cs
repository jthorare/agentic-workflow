namespace Aw.Sindri.Features.MarkWorkflowRunSeen;

/// <summary>A note as the person saw it on Needs you.</summary>
/// <param name="Id">The row's id.</param>
/// <param name="Since">The row's time: a later post of the same row is a note the person did not see.</param>
internal sealed record ShownNotice(string Id, DateTimeOffset Since);

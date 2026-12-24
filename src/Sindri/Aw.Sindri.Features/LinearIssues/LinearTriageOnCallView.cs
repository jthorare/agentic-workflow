namespace Aw.Sindri.Features.LinearIssues;

/// <summary>Current on-call auto-triage configuration and runtime baseline status (#5249).</summary>
/// <param name="Enabled">Whether incoming on-call Linear bug assignments auto-start the workflow.</param>
/// <param name="Configured">True when the profile holds a 'boards.triage' block.</param>
/// <param name="AssigneeId">Configured immutable Linear assignee ID, or the viewer ID when defaulted.</param>
/// <param name="AssigneeName">Human-readable assignee name (viewer name when defaulted), or null.</param>
/// <param name="BugLabelId">Configured immutable Linear Bug label ID, or null.</param>
/// <param name="WorkflowSlug">Target workflow slug ('bug-to-pr' by default).</param>
/// <param name="DestinationSummary">Short summary of the configured destination repo/team mapping.</param>
/// <param name="LastBaselineAt">When the existing backlog was first baselined, or null before baseline.</param>
internal sealed record LinearTriageOnCallView(
    bool Enabled,
    bool Configured,
    string? AssigneeId,
    string? AssigneeName,
    string? BugLabelId,
    string WorkflowSlug,
    string DestinationSummary,
    DateTimeOffset? LastBaselineAt);

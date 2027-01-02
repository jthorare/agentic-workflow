namespace Aw.Sindri.Contracts.Linear;

/// <summary>On-call auto-triage configuration and runtime status returned by GET /sindri/linear/triage (#5249).</summary>
public sealed record LinearTriageOnCall(
    bool Enabled,
    bool Configured,
    string? AssigneeId,
    string? AssigneeName,
    string? BugLabelId,
    string WorkflowSlug,
    string DestinationSummary,
    DateTimeOffset? LastBaselineAt);

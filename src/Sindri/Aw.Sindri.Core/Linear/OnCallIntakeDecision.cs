namespace Aw.Sindri.Core.Linear;

/// <summary>The result of <see cref="OnCallIntakeRules.Evaluate"/> (#5249).</summary>
/// <param name="Outcome">Whether to skip, start the workflow, or escalate to the owner.</param>
/// <param name="Reason">Stable machine-readable reason ('disabled', 'baseline_pending', 'duplicate', 'reassigned_away', 'missing_bug_label', 'state_not_allowed', 'ambiguous_repo', 'matched', etc.).</param>
/// <param name="Repo">Resolved destination repository name when <paramref name="Outcome"/> is <see cref="OnCallIntakeOutcome.Start"/>.</param>
/// <param name="WorkflowSlug">Target workflow slug (default 'bug-to-pr') when starting.</param>
/// <param name="TriggerPayloadJson">JSON payload with fenced untrusted issue fields and explicit autoClose=false / autoMerge=false guardrails.</param>
public sealed record OnCallIntakeDecision(
    OnCallIntakeOutcome Outcome,
    string Reason,
    string? Repo = null,
    string? WorkflowSlug = null,
    string? TriggerPayloadJson = null);

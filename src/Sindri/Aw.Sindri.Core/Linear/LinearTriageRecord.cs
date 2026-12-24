namespace Aw.Sindri.Core.Linear;

/// <summary>One persisted local triage decision or snooze for a Linear issue key (#5249).</summary>
/// <param name="IssueKey">Linear issue key (for example 'ENG-42').</param>
/// <param name="Action">One of <see cref="LinearTriageActionKind"/>.</param>
/// <param name="ActedAt">When the owner acted.</param>
/// <param name="SnoozeUntil">When a snoozed issue returns to the triage queue; null for non-snooze actions.</param>
/// <param name="DuplicateOf">Optional duplicate issue key.</param>
/// <param name="RunRef">Workflow run ID when <see cref="LinearTriageActionKind.AcceptAndStart"/> started a run.</param>
/// <param name="SyncedToLinear">True when the mutation was sent to Linear; false when recorded locally only.</param>
/// <param name="Message">Short human-readable outcome note.</param>
public sealed record LinearTriageRecord(
    string IssueKey,
    string Action,
    DateTimeOffset ActedAt,
    DateTimeOffset? SnoozeUntil,
    string? DuplicateOf,
    string? RunRef,
    bool SyncedToLinear,
    string Message);

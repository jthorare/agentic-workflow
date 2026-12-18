namespace Aw.Sindri.Core.Linear;

/// <summary>One Linear assignment or label event evaluated by <see cref="OnCallIntakeRules"/> using immutable Linear IDs (#5249).</summary>
/// <param name="DeliveryKey">Stable deduplication key for the Linear history entry (for example 'linear:h-90:assigned:usr-joi').</param>
/// <param name="EventKind">Catalog event key ('linear.issue.assigned' or 'linear.issue.labeled').</param>
/// <param name="IssueRef">Immutable Linear issue ID.</param>
/// <param name="Identifier">Human-readable issue key (for example 'ENG-101').</param>
/// <param name="TeamRef">Immutable Linear team ID.</param>
/// <param name="TeamKey">Linear team key (for example 'ENG').</param>
/// <param name="Title">Issue title (untrusted Linear text).</param>
/// <param name="Description">Issue description (untrusted Linear text), or null.</param>
/// <param name="Url">Issue URL.</param>
/// <param name="CurrentAssignee">Issue's current assignee ID at recheck time, or null when unassigned.</param>
/// <param name="ToAssignee">Assignee ID from an assignment history entry, or null for label events.</param>
/// <param name="AddedLabel">Label ID from a label history entry, or null for assignment events.</param>
/// <param name="CurrentState">Issue's current workflow state ID at recheck time, or null.</param>
/// <param name="CurrentStateType">Issue's current workflow state type ('triage', 'backlog', 'unstarted', 'started', 'completed', 'canceled'), or null.</param>
/// <param name="CurrentLabels">Issue's current label IDs at recheck time.</param>
/// <param name="OccurredAt">When the Linear history event occurred.</param>
public sealed record OnCallIntakeCandidate(
    string DeliveryKey,
    string EventKind,
    string IssueRef,
    string Identifier,
    string TeamRef,
    string TeamKey,
    string Title,
    string? Description,
    string Url,
    string? CurrentAssignee,
    string? ToAssignee,
    string? AddedLabel,
    string? CurrentState,
    string? CurrentStateType,
    IReadOnlyList<string> CurrentLabels,
    DateTimeOffset OccurredAt);

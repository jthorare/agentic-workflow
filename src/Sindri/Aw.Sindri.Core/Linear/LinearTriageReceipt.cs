namespace Aw.Sindri.Core.Linear;

/// <summary>Idempotent receipt for one <c language="text">LinearClientId</c> triage action (#5249), so retries never duplicate Linear writes or workflow runs.</summary>
/// <param name="ClientKey">The caller's idempotency UUID.</param>
/// <param name="IssueKey">Linear issue key.</param>
/// <param name="Action">The triage action that ran.</param>
/// <param name="SyncedToLinear">True when written to Linear; false when recorded locally.</param>
/// <param name="RunRef">Started workflow run ID, if any.</param>
/// <param name="WorkflowStatus">Workflow start status ('started', 'queued', 'skipped', 'not_configured', or null).</param>
/// <param name="Message">Short outcome sentence.</param>
/// <param name="RecordedAt">When the action was recorded.</param>
public sealed record LinearTriageReceipt(
    string ClientKey,
    string IssueKey,
    string Action,
    bool SyncedToLinear,
    string? RunRef,
    string? WorkflowStatus,
    string Message,
    DateTimeOffset RecordedAt);

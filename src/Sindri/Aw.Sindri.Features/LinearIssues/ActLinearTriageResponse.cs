namespace Aw.Sindri.Features.LinearIssues;

/// <summary>Answer of POST /sindri/linear/triage/{key}/act (#5249).</summary>
/// <param name="Outcome">'applied' (or 'replayed' on an idempotent retry with the same clientId).</param>
/// <param name="Key">Linear issue key.</param>
/// <param name="Action">Triage action applied.</param>
/// <param name="ClientId">Caller's idempotency client ID.</param>
/// <param name="SyncedToLinear">True when the state change was written to Linear; false when recorded locally only.</param>
/// <param name="RunId">Started workflow run ID when 'accept_and_start' launched a workflow, else null.</param>
/// <param name="WorkflowStatus">Workflow start status ('started', 'queued', 'skipped', 'not_configured', or null).</param>
/// <param name="Message">Short human-readable summary for the UI banner.</param>
internal sealed record ActLinearTriageResponse(
    string Outcome,
    string Key,
    string Action,
    string ClientId,
    bool SyncedToLinear,
    string? RunId,
    string? WorkflowStatus,
    string Message);

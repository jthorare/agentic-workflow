namespace Aw.Sindri.Ui.Api.Linear;

/// <summary>Response of POST /sindri/linear/triage/{key}/act (#5249).</summary>
internal sealed record LinearTriageActResult(
    string Outcome,
    string Key,
    string Action,
    string ClientId,
    bool SyncedToLinear,
    string? RunId,
    string? WorkflowStatus,
    string Message);

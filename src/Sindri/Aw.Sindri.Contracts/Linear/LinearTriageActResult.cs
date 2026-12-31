namespace Aw.Sindri.Contracts.Linear;

/// <summary>Response of POST /sindri/linear/triage/{key}/act (#5249).</summary>
public sealed record LinearTriageActResult(
    string Outcome,
    string Key,
    string Action,
    string ClientId,
    bool SyncedToLinear,
    string? RunId,
    string? WorkflowStatus,
    string Message)
{
    /// <inheritdoc />
    public override string ToString() => "LinearTriageActResult(hidden)";
}

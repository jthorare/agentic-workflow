namespace Aw.Sindri.Contracts.Linear;

/// <summary>Request body for POST /sindri/linear/triage/{key}/act (#5249).</summary>
public sealed record LinearTriageActBody(
    string Action,
    string ClientId,
    string? DuplicateOf = null,
    int? SnoozeHours = null,
    string? Repo = null);

namespace Aw.Sindri.Ui.Api.Linear;

/// <summary>Request body for POST /sindri/linear/triage/{key}/act (#5249).</summary>
internal sealed record LinearTriageActBody(
    string Action,
    string ClientId,
    string? DuplicateOf = null,
    int? SnoozeHours = null,
    string? Repo = null);

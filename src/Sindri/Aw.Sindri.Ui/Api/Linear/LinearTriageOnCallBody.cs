namespace Aw.Sindri.Ui.Api.Linear;

/// <summary>Request body for POST /sindri/linear/triage/on-call (#5249).</summary>
internal sealed record LinearTriageOnCallBody(bool Enabled);

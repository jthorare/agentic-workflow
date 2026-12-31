namespace Aw.Sindri.Contracts.Linear;

/// <summary>Request body for POST /sindri/linear/triage/on-call (#5249).</summary>
public sealed record LinearTriageOnCallBody(bool Enabled);

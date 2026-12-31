namespace Aw.Sindri.Contracts.Linear;

/// <summary>Response of POST /sindri/linear/triage/on-call (#5249).</summary>
public sealed record LinearTriageOnCallResult(LinearTriageOnCall OnCall, bool Changed, bool Baselined);

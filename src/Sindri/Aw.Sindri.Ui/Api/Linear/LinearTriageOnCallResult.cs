namespace Aw.Sindri.Ui.Api.Linear;

/// <summary>Response of POST /sindri/linear/triage/on-call (#5249).</summary>
internal sealed record LinearTriageOnCallResult(LinearTriageOnCall OnCall, bool Changed, bool Baselined);

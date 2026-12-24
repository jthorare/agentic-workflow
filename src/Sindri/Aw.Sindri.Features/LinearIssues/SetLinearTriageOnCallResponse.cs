namespace Aw.Sindri.Features.LinearIssues;

/// <summary>Answer of POST /sindri/linear/triage/on-call (#5249).</summary>
/// <param name="OnCall">Updated on-call auto-triage status.</param>
/// <param name="Changed">True when the profile value changed.</param>
/// <param name="Baselined">True when enabling recorded the initial backlog baseline.</param>
internal sealed record SetLinearTriageOnCallResponse(LinearTriageOnCallView OnCall, bool Changed, bool Baselined);

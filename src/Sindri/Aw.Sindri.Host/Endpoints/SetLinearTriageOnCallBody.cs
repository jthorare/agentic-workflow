using Aw.Sindri.Features.LinearIssues;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>Request body for POST /sindri/linear/triage/on-call (#5249).</summary>
/// <param name="Enabled">Whether on-call auto-triage is enabled.</param>
internal sealed record SetLinearTriageOnCallBody(bool Enabled)
{
    internal SetLinearTriageOnCallRequest ToRequest() => new(Enabled);
}

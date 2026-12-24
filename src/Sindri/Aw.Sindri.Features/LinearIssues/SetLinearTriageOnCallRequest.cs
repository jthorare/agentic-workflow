using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>POST /sindri/linear/triage/on-call (#5249): owner-only toggle for on-call Linear auto-triage.</summary>
/// <param name="Enabled">True to enable on-call auto-triage; false to disable while preserving existing cards, decisions and history.</param>
internal sealed record SetLinearTriageOnCallRequest(bool Enabled) : ICommand<SetLinearTriageOnCallResponse>;

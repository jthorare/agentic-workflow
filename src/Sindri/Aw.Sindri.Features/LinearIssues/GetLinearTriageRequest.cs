using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>GET /sindri/linear/triage (#5249): returns synced Linear triage issues and on-call auto-triage status.</summary>
internal sealed record GetLinearTriageRequest : IQuery<GetLinearTriageResponse>;

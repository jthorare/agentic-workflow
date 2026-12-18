using Aw.Sindri.Core.Evolve;

namespace Aw.Sindri.Features.ReleaseProposal;

/// <summary>The proposal as released.</summary>
/// <param name="Proposal">Its summary.</param>
internal sealed record ReleaseProposalResponse(ProposalSummary Proposal);

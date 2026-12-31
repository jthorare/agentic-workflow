namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The proposal as released.</summary>
/// <param name="Proposal">Its summary.</param>
public sealed record ReleaseProposalResponse(ProposalSummary Proposal);

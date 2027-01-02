namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The proposal as rejected.</summary>
/// <param name="Proposal">Its summary.</param>
public sealed record RejectProposalResponse(ProposalSummary Proposal);

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The proposals.</summary>
/// <param name="Proposals">One summary per proposal.</param>
public sealed record ListProposalsResponse(IReadOnlyList<ProposalSummary> Proposals);

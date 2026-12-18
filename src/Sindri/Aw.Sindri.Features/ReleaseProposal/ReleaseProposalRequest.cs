using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Evolve;

namespace Aw.Sindri.Features.ReleaseProposal;

/// <summary>The owner puts a parked proposal back in the queue (POST /sindri/proposals/{id}/release, 'sindri proposal release'): held to proposed with its attempts reset.</summary>
/// <param name="Id">The proposal.</param>
internal sealed record ReleaseProposalRequest(ProposalId Id) : ICommand<ReleaseProposalResponse>;

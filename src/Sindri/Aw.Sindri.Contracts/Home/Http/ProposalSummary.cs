using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>One proposal as the reads show it (GET /sindri/proposals, 'sindri proposals'). Title and target are model output: a client fences them as untrusted.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Kind">What it changes.</param>
/// <param name="Target">What it changes, by name.</param>
/// <param name="Title">Its title.</param>
/// <param name="State">Where it stands.</param>
/// <param name="Tier">Its tier.</param>
/// <param name="Attempts">Gate runs so far.</param>
/// <param name="HeldReason">Why the gate held it last, naming the layer only; null when it isn't held.</param>
/// <param name="UpdatedAt">When it last changed.</param>
public sealed record ProposalSummary(
    ProposalId Id,
    ProposalKind Kind,
    string Target,
    string Title,
    ProposalState State,
    ProposalTier Tier,
    int Attempts,
    string? HeldReason,
    DateTimeOffset UpdatedAt);

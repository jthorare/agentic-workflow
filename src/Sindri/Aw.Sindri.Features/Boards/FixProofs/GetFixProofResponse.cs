using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>A card's check and its newest proof.</summary>
/// <param name="CheckHash">The hash of the check the card has now, or null when it has none.</param>
/// <param name="Proof">The newest proof, or null when there is none.</param>
/// <param name="Age">Whether the proof still speaks for the card; null without a proof.</param>
public sealed record GetFixProofResponse(string? CheckHash, FixProof? Proof, ProofAge? Age);

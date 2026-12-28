namespace Aw.Sindri.Features.AttachArtifact;

/// <summary>What the call did.</summary>
/// <param name="Link">The pull request's link.</param>
/// <param name="Marker">The idempotency marker: "sindri-artifact:" and the SHA-256 of the sanitized content set.</param>
/// <param name="Posted">True when this call posted the comment; false when the same set was posted before.</param>
/// <param name="Files">The proofs, in the order given.</param>
public sealed record AttachArtifactResponse(string Link, string Marker, bool Posted, IReadOnlyList<AttachedProof> Files);

namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>One piece of proof for a requirement, as the proof source found it.</summary>
/// <param name="Requirement">The requirement id it proves.</param>
/// <param name="Origin">Where it comes from.</param>
/// <param name="PullLink">The pull request it belongs to ('owner/name#n'), when known.</param>
/// <param name="Head">The head commit the proof ran on.</param>
/// <param name="MergeBase">The merge base the proof ran against.</param>
/// <param name="ScopeDigest">The brief digest the proof was taken under.</param>
/// <param name="ArtifactDigests">The digests of its artifacts.</param>
/// <param name="Readable">False when an artifact can't be read by a reviewer, or an outside ref doesn't resolve.</param>
/// <param name="Passed">True only when the check that produced the proof passed; a failed or unknown outcome never verifies.</param>
public sealed record ProofEntry(string Requirement, ProofOrigin Origin, string? PullLink, string Head, string MergeBase, string ScopeDigest, IReadOnlyList<string> ArtifactDigests, bool Readable, bool Passed);

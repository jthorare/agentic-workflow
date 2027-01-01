namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>The two commits of a proof.</summary>
/// <param name="Old">Before the repair.</param>
/// <param name="New">With the repair.</param>
internal sealed record ProofCommitPair(string Old, string New);

namespace Aw.Sindri.Core.Forge;

/// <summary>One commit of a branch with the checks on it.</summary>
/// <param name="Sha">The commit.</param>
/// <param name="Runs">Its check runs; empty when it has none.</param>
/// <param name="Truncated">The commit has more checks than were read, so nothing is known from it.</param>
public sealed record BranchCommitChecks(string Sha, IReadOnlyList<PullCheckRun> Runs, bool Truncated = false);

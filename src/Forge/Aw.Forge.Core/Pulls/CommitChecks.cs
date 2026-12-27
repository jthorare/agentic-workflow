namespace Aw.Forge.Core.Pulls;

/// <summary>One commit of a branch with the checks on it.</summary>
/// <param name="Sha">The commit.</param>
/// <param name="Runs">Its check runs and commit statuses; empty when it has none.</param>
/// <param name="Truncated">The commit has more checks than were read, so <paramref name="Runs"/> is not all of them.</param>
public sealed record CommitChecks(string Sha, IReadOnlyList<CheckRun> Runs, bool Truncated = false);

namespace Aw.Sindri.Core.Checks;

/// <summary>A commit a push would send to the remote.</summary>
/// <param name="Sha">The full commit id.</param>
/// <param name="Parents">The full ids of its parents, the first parent first; empty for a root commit.</param>
public sealed record OutgoingCommit(string Sha, IReadOnlyList<string> Parents);

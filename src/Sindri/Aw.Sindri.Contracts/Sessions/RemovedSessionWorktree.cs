namespace Aw.Sindri.Contracts.Sessions;

/// <summary>The worktree of a one-off session, removed.</summary>
/// <param name="ActId">ActId: the key the start used.</param>
/// <param name="Path">Path: the folder that was removed.</param>
public sealed record RemovedSessionWorktree(string ActId, string Path);

namespace Aw.Sindri.Ui.Api.Sessions;

/// <summary>The worktree of a one-off session, removed.</summary>
/// <param name="ActId">ActId: the key the start used.</param>
/// <param name="Path">Path: the folder that was removed.</param>
internal sealed record RemovedSessionWorktree(string ActId, string Path);

namespace Aw.Sindri.Core.Launches;

/// <summary>The place a new agent of a card takes over (issue 5696).</summary>
/// <param name="Old">The earlier launch.</param>
/// <param name="RepoPath">The repo's checkout.</param>
/// <param name="Folder">The worktree the earlier agent worked in.</param>
public sealed record LaunchTakeover(LaunchRow Old, string RepoPath, string Folder);

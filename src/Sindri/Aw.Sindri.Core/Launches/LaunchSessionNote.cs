namespace Aw.Sindri.Core.Launches;

/// <summary>Which agent a node's launch runs and where.</summary>
/// <param name="Agent">The agent's id.</param>
/// <param name="Worktree">The launch's worktree.</param>
/// <param name="Since">When the launch was noted; the agent's records older than this are another session's.</param>
public sealed record LaunchSessionNote(string Agent, string Worktree, DateTimeOffset Since);

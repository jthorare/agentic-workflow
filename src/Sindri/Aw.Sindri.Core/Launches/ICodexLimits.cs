namespace Aw.Sindri.Core.Launches;

/// <summary>Whether a Codex session stopped on its usage limit. Codex has no hook for it; its rollout file says so.</summary>
public interface ICodexLimits
{
    /// <summary>Whether the newest turn of a Codex session in <paramref name="worktree"/>, written since <paramref name="since"/>, ended on the usage limit.</summary>
    /// <param name="worktree">The session's working directory.</param>
    /// <param name="since">When the launch started.</param>
    /// <returns>True when it did.</returns>
    public bool Stopped(string worktree, DateTimeOffset since);
}

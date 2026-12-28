namespace Aw.Sindri.Core.Mate;

/// <summary>The agent a line is typed to (issue 7040).</summary>
/// <param name="tmuxSession">The tmux session's name.</param>
/// <param name="pid">The agent's process id.</param>
/// <param name="startTicks">The agent's start time: with the pid, the process's identity.</param>
/// <param name="codex">Whether the agent is Codex, whose input box may come without a frame.</param>
public sealed class TypingTarget(string tmuxSession, int pid, long startTicks, bool codex)
{
    /// <summary>The tmux session's name.</summary>
    public string TmuxSession { get; } = tmuxSession;

    /// <summary>The agent's process id.</summary>
    public int Pid { get; } = pid;

    /// <summary>The agent's start time.</summary>
    public long StartTicks { get; } = startTicks;

    /// <summary>Whether the agent is Codex.</summary>
    public bool Codex { get; } = codex;
}

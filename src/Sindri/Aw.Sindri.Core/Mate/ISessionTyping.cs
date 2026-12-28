
namespace Aw.Sindri.Core.Mate;

/// <summary>Types into an agent that runs in a session on Sindri's own tmux server (issue 7040).</summary>
public interface ISessionTyping
{
    /// <summary>Asks tmux whether this very process runs in the session's pane now.</summary>
    /// <param name="tmuxSession">The tmux session's name.</param>
    /// <param name="pid">The agent's process id.</param>
    /// <param name="startTicks">The agent's start time: with the pid, the process's identity.</param>
    /// <param name="cancellationToken">Cancels the question.</param>
    /// <returns>True when it does; false when it doesn't or nobody can tell.</returns>
    public ValueTask<bool> IsThere(string tmuxSession, int pid, long startTicks, CancellationToken cancellationToken);

    /// <summary>Types one line and Enter, once, and checks <see cref="IsThere"/> right before the text and before Enter.</summary>
    /// <param name="tmuxSession">The tmux session's name.</param>
    /// <param name="pid">The agent's process id.</param>
    /// <param name="startTicks">The agent's start time.</param>
    /// <param name="codex">Whether the agent is Codex, whose input box may come without a frame.</param>
    /// <param name="line">One line without control characters.</param>
    /// <param name="cancellationToken">Cancels the typing; a line that was started is then <see cref="MateSend.Uncertain"/>.</param>
    /// <returns>What became of it.</returns>
    public ValueTask<MateSend> Send(string tmuxSession, int pid, long startTicks, bool codex, string line, CancellationToken cancellationToken);
}

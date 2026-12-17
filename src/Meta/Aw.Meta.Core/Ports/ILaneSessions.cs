using Aw.Kernel;
using Aw.Meta.Core.Ids;
using Aw.Meta.Core.Lanes;

namespace Aw.Meta.Core.Ports;

/// <summary>
/// The session a Claude lane runs now. Claude Code keeps the current id in ~/.claude/sessions/&lt;pid&gt;.json and changes it on /clear,
/// whereas lane-sessions/&lt;lane&gt; is written only by the hooks of non-Claude lanes.
/// </summary>
public interface ILaneSessions
{
    /// <summary>Finds the current session id of the Claude running in a lane's tmux session.</summary>
    /// <param name="session">The tmux session name ("team-lane").</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The id, or null when there is no such session, no Claude under its pane, or no record of it.</returns>
    public ValueTask<Result<SessionId?>> Current(string session, CancellationToken cancellationToken);

    /// <summary>What the Claude running in a lane's tmux session is doing, in Claude Code's own words: "busy" in a turn, "waiting" with a dialog open, "idle" or "shell" (a background shell runs) at its prompt.</summary>
    /// <param name="session">The tmux session name ("team-lane").</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The status, or null when there is no such session, no Claude under its pane, or a record that names none (an older Claude Code).</returns>
    public ValueTask<Result<string?>> Status(string session, CancellationToken cancellationToken);

    /// <summary>The Claude running in a lane's tmux session: its session id, what it is doing and since when, all from one read. Unlike <see cref="Current"/> it tells "no Claude" from "can't tell".</summary>
    /// <param name="session">The tmux session name ("team-lane").</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The Claude, null when there is no such session or no Claude under its pane, or an error when that can't be read at the moment (tmux, the process table or the record).</returns>
    public ValueTask<Result<LaneClaude?>> Read(string session, CancellationToken cancellationToken);
}

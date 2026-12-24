using Aw.Kernel;
using Aw.Meta.Core.Ids;

namespace Aw.Meta.Core.Lanes;

/// <summary>The Claude that runs in a lane's tmux session, as its sessions record names it at one moment.</summary>
/// <param name="Session">The session id it runs now.</param>
/// <param name="Status">What it is doing, in Claude Code's own words: "busy" in a turn, "waiting" with a dialog open, "idle" or "shell" (a background shell runs) at its prompt; null when the record names none (an older Claude Code).</param>
/// <param name="Since">When that session started: the last /clear or resume, else the start of the process; null when the record has neither time.</param>
public sealed record LaneClaude(SessionId Session, string? Status, DateTimeOffset? Since)
{
    /// <summary>Whether a turn runs, from one read of a lane's Claude.</summary>
    /// <param name="read">What ILaneSessions.Read gave.</param>
    /// <returns>The state; a failed read is Unreadable, never a guess.</returns>
    internal static LaneTurnState Turn(Result<LaneClaude?> read) => read.IsError
        ? LaneTurnState.Unreadable
        : read.Value?.Status switch
        {
            "busy" or "waiting" => LaneTurnState.Running,
            "idle" or "shell" => LaneTurnState.AtPrompt,
            _ => LaneTurnState.Unsaid,
        };
}

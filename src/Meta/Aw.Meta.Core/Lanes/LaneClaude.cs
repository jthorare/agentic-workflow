using Aw.Meta.Core.Ids;

namespace Aw.Meta.Core.Lanes;

/// <summary>The Claude that runs in a lane's tmux session, as its sessions record names it at one moment.</summary>
/// <param name="Session">The session id it runs now.</param>
/// <param name="Status">What it is doing, in Claude Code's own words: "busy" in a turn, "waiting" with a dialog open, "idle" or "shell" (a background shell runs) at its prompt; null when the record names none (an older Claude Code).</param>
/// <param name="Since">When that session started: the last /clear or resume, else the start of the process; null when the record has neither time.</param>
public sealed record LaneClaude(SessionId Session, string? Status, DateTimeOffset? Since);

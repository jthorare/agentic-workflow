using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-AGENT-012: the repo of a one-off start is not in the profile, or its folder is gone (agents spec §15.8); the message carries the folder path.</summary>
    public static readonly ErrorDefinition AgentRepoUnusable = new("SND-AGENT-012", ErrorKind.Invalid, "The repo is not in the profile, or its folder is gone");

    /// <summary>SND-AGENT-013: the agent of a one-off start is not installed or not signed in (agents spec §15.8); the message carries the sign-in command.</summary>
    public static readonly ErrorDefinition AgentNotReady = new("SND-AGENT-013", ErrorKind.Invalid, "The agent is not installed or not signed in");

    /// <summary>SND-AGENT-014: the one-off worktree could not be made, tmux is not installed, or tmux did not start the session in 4 s (agents spec §15.8); the half-made session and worktree are removed. The spec answers HTTP 503 (Unavailable).</summary>
    public static readonly ErrorDefinition AgentStartFailed = new("SND-AGENT-014", ErrorKind.Unavailable, "The session could not be started");

    /// <summary>SND-AGENT-017: the prompt of a one-off start is over 8,000 characters (agents spec §15.8).</summary>
    public static readonly ErrorDefinition AgentPromptTooLong = new("SND-AGENT-017", ErrorKind.Invalid, "The prompt is over 8,000 characters");

    /// <summary>SND-AGENT-018: the one-off worktree was not removed: it has changes, or it is not a worktree a start made (agents spec §15.8); the message carries the git status summary.</summary>
    public static readonly ErrorDefinition AgentWorktreeKept = new("SND-AGENT-018", ErrorKind.Conflict, "The worktree was not removed");

    /// <summary>SND-AGENT-015: the session has no tmux pane to attach (Warp, IDE, plain terminal; agents spec §15.8); the message carries the host kind.</summary>
    public static readonly ErrorDefinition AgentNoPane = new("SND-AGENT-015", ErrorKind.Conflict, "The session has no tmux pane to attach");

    /// <summary>SND-AGENT-016: the tmux server or the session is gone (agents spec §15.8). The spec says HTTP 410; ErrorKind has no gone kind, so it answers 404 until one is added.</summary>
    public static readonly ErrorDefinition AgentPaneGone = new("SND-AGENT-016", ErrorKind.NotFound, "The tmux server or session is gone");

    /// <summary>SND-AGENT-019: the server-enforced limit of simultaneous live terminal WebSocket streams (12) has been reached (boards spec PR 12).</summary>
    public static readonly ErrorDefinition AgentTerminalLimitReached = new("SND-AGENT-019", ErrorKind.Conflict, "Too many simultaneous live terminal streams are open");

    /// <summary>SND-AGENT-020: Sindri can't tell yet whether the session is there: no scan has finished, the last one couldn't ask tmux, or tmux took too long. A client tries again.</summary>
    public static readonly ErrorDefinition AgentPaneUnknown = new("SND-AGENT-020", ErrorKind.Unavailable, "Sindri can't tell yet whether the session is there");

    /// <summary>SND-AGENT-021: the act id of a one-off start was used before, and the agent it made has ended (after a computer restart, for one) or runs in another repo or as another agent. Nothing is started; a new start takes a new act id.</summary>
    public static readonly ErrorDefinition AgentStartEnded = new("SND-AGENT-021", ErrorKind.Conflict, "The agent this start made has ended");

    private static ErrorDefinition[] EveryAgentStart() => [AgentRepoUnusable, AgentNoPane, AgentPaneGone, AgentPaneUnknown, AgentNotReady, AgentStartFailed, AgentPromptTooLong, AgentWorktreeKept, AgentTerminalLimitReached, AgentStartEnded];
}


namespace Aw.Sindri.Core.Launch;

/// <summary>The names of the flat per-launch files under <c lang="text">$AW_SINDRI_HOME/launches/</c> (launcher L-9): shared by the launcher, 'session wrap' and the id hook.</summary>
public static class LaunchFiles
{
    /// <summary>The directory under Sindri's home.</summary>
    public const string Directory = "launches";

    /// <summary>The capture rule's file name for <paramref name="launch"/>.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>'&lt;id&gt;.capture.json'.</returns>
    public static string CaptureName(LaunchId launch) => launch.Value + ".capture.json";

    /// <summary>The file the id hook writes for <paramref name="launch"/>.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>'&lt;id&gt;.session-id'.</returns>
    public static string SessionIdName(LaunchId launch) => launch.Value + ".session-id";

    /// <summary>The end of the name of the file a Step session's Stop hook touches when its turn ends (and its prompt hook deletes when a new turn starts).</summary>
    public const string TurnEndedSuffix = ".turn-ended";

    /// <summary>The file the Stop hook touches for <paramref name="launch"/>.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>'&lt;id&gt;.turn-ended'.</returns>
    public static string TurnEndedName(LaunchId launch) => launch.Value + TurnEndedSuffix;

    /// <summary>The end of the name of the file the StopFailure hook touches when an API error ends the turn (a new prompt deletes it).</summary>
    public const string TurnFailedSuffix = ".turn-failed";

    /// <summary>The end of the name of the file that asks for a node's work to continue on another agent ('sindri wf switch').</summary>
    public const string SwitchSuffix = ".switch";

    /// <summary>The proxy could not verify a reservation for this launch.</summary>
    public const string QuotaRefusedSuffix = ".quota-refused";

    /// <summary>The marker of a launch the owner paused at the daily cap.</summary>
    public const string QuotaPausedSuffix = ".quota-paused";

    /// <summary>The end of the name of the file that says which agent and worktree a node's launch has, for the watches that read the agent's own records.</summary>
    public const string SessionNoteSuffix = ".session-note";

    /// <summary>What the StopFailure hook writes into that file when the API error is a usage or billing limit.</summary>
    public const string TurnLimitMark = "limit";

    /// <summary>The file the StopFailure hook touches for <paramref name="launch"/>.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>'&lt;id&gt;.turn-failed'.</returns>
    public static string TurnFailedName(LaunchId launch) => launch.Value + TurnFailedSuffix;

    /// <summary>The end of the name of the file the SessionStart hook touches: the agent has reported its start.</summary>
    public const string StartedSuffix = ".started";

    /// <summary>The file the SessionStart hook touches for <paramref name="launch"/>.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>'&lt;id&gt;.started'.</returns>
    public static string StartedName(LaunchId launch) => launch.Value + StartedSuffix;

    /// <summary>The end of the name of the file the PreToolUse hook touches while a tool call runs (PostToolUse, PostToolUseFailure, Stop and StopFailure delete it).</summary>
    public const string ToolRunningSuffix = ".tool-running";

    /// <summary>The file the PreToolUse hook touches for <paramref name="launch"/>.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>'&lt;id&gt;.tool-running'.</returns>
    public static string ToolRunningName(LaunchId launch) => launch.Value + ToolRunningSuffix;

    /// <summary>The end of the name of the file the Stop hook touches while the agent's background work still runs (the next Stop with none deletes it, as StopFailure does; issue 6198).</summary>
    public const string BackgroundWorkSuffix = ".background-work";

    /// <summary>The file the Stop hook keeps for <paramref name="launch"/> while background work runs.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>'&lt;id&gt;.background-work'.</returns>
    public static string BackgroundWorkName(LaunchId launch) => launch.Value + BackgroundWorkSuffix;

    /// <summary>The end of the name of the file the Stop hook writes once, at the first turn end that leaves background work: its time is how long the session has waited (issue 6245). A tool call or a turn end with none deletes it; a prompt does not.</summary>
    public const string BackgroundSinceSuffix = ".background-since";

    /// <summary>The file that says since when <paramref name="launch"/>'s session has waited for its background work.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>'&lt;id&gt;.background-since'.</returns>
    public static string BackgroundSinceName(LaunchId launch) => launch.Value + BackgroundSinceSuffix;

    /// <summary>The end of the name of the file that holds the ledger sequence of the launch's waiting line on Needs you, so it can be cleared (issue 6245).</summary>
    public const string WaitingNotedSuffix = ".waiting-noted";

    /// <summary>The file that holds that sequence for <paramref name="launch"/>.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>'&lt;id&gt;.waiting-noted'.</returns>
    public static string WaitingNotedName(LaunchId launch) => launch.Value + WaitingNotedSuffix;

    /// <summary>The end of the name of the file the idle sweep touches when it reminded a session that waits for background work to report; its own file, so the API-error re-prompt stays due.</summary>
    public const string RemindedSuffix = ".reminded";

    /// <summary>The file the idle sweep touches for <paramref name="launch"/> after that reminder.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>'&lt;id&gt;.reminded'.</returns>
    public static string RemindedName(LaunchId launch) => launch.Value + RemindedSuffix;

    /// <summary>The end of the name of the file the idle sweep touches when it sent a stalled session its one re-prompt.</summary>
    public const string NudgedSuffix = ".nudged";

    /// <summary>The file the idle sweep touches for <paramref name="launch"/> after its re-prompt.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>'&lt;id&gt;.nudged'.</returns>
    public static string NudgedName(LaunchId launch) => launch.Value + NudgedSuffix;

    /// <summary>The end of the name of the file a skill launch's prompt hook touches when a prompt starts a turn (a background task's notice is a prompt too).</summary>
    public const string PromptedSuffix = ".prompted";

    /// <summary>The file the prompt hook touches for <paramref name="launch"/>.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>'&lt;id&gt;.prompted'.</returns>
    public static string PromptedName(LaunchId launch) => launch.Value + PromptedSuffix;

    /// <summary>The end of the name of the file a skill launch's prompt hook touches when the owner's own prompt starts a turn: not a background task's notice, nor another session's message (issue 5956).</summary>
    public const string OwnerPromptedSuffix = ".owner-prompted";

    /// <summary>Appended to the launch id: the line Sindri is typing into the session by itself, so the prompt hook marks it as nobody's.</summary>
    public const string SindriLineSuffix = ".sindri-line";

    /// <summary>Appended to the launch id: the brief of the card's column, which the prompt hook prints with exactly the text it was written for (issue 6858).</summary>
    public const string BriefSuffix = ".brief";

    /// <summary>Appended to the launch id: present once Sindri typed a line by itself, so no other mark stands in for a prompt of the owner.</summary>
    public const string SindriPromptedSuffix = ".sindri-prompted";

    /// <summary>The file the prompt hook touches for <paramref name="launch"/> on the owner's own prompt.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>'&lt;id&gt;.owner-prompted'.</returns>
    public static string OwnerPromptedName(LaunchId launch) => launch.Value + OwnerPromptedSuffix;

    /// <summary>The end of the name of the file the engine touches while a person holds a graph node's session (PR 7), so the idle sweep leaves it alone.</summary>
    public const string TakenOverSuffix = ".taken-over";

    /// <summary>The file that marks <paramref name="launch"/>'s session as held by a person.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>'&lt;id&gt;.taken-over'.</returns>
    public static string TakenOverName(LaunchId launch) => launch.Value + TakenOverSuffix;

    /// <summary>The end of the name of the file the engine touches while a 'run_skill' node's session waits on its owner (#4915), so the idle sweep leaves it alone.</summary>
    public const string OwnerWaitingSuffix = ".owner-waiting";

    /// <summary>The file that marks <paramref name="launch"/>'s session as waiting on its owner.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>'&lt;id&gt;.owner-waiting'.</returns>
    public static string OwnerWaitingName(LaunchId launch) => launch.Value + OwnerWaitingSuffix;

    /// <summary>The end of the name of the file a session's queued test run keeps fresh while it waits for a lock (the bug-fix skill's 'locked.sh'): '&lt;since epoch seconds&gt; &lt;qa-stack|heavy-job&gt;'.</summary>
    public const string LockWaitSuffix = ".lock-wait";

    /// <summary>The file that says <paramref name="launch"/>'s session is queued for a lock.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>'&lt;id&gt;.lock-wait'.</returns>
    public static string LockWaitName(LaunchId launch) => launch.Value + LockWaitSuffix;

    /// <summary>The end of the name of the fallback heartbeat note file written by a wrap whose home is read-only (issue 6707).</summary>
    public const string WrapLogSuffix = ".wrap.log";

    /// <summary>The fallback heartbeat note file for <paramref name="launch"/>.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>'&lt;id&gt;.wrap.log'.</returns>
    public static string WrapLogName(LaunchId launch) => launch.Value + WrapLogSuffix;
}

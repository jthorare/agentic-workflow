using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Launches;

/// <summary>Session activity and brief delivery for a card agent. Does not expose authentication, retirement or cleanup.</summary>
public interface ILaunchSignals
{
    /// <summary>When the launch's session last ended a turn: the Stop hook's file, gone again once a new prompt starts a turn.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>When the turn ended, or null while a turn runs or the session has no such hook.</returns>
    public DateTimeOffset? TurnEndedAt(LaunchId launch);

    /// <summary>Whether a turn of the launch's session ever ended or failed, as far as the hooks' files told; it stays true after the session.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>True when the launch's conversation is known to exist.</returns>
    public bool HadTurn(LaunchId launch) => false;

    /// <summary>False while Sindri gave the launch's agent a session-start hook and nothing of it has reported yet: neither that hook, nor a turn, a prompt
    /// or a tool call. Sindri types into no such agent, for text typed earlier can get lost. True for an agent that got no such hook.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>Whether Sindri may type into it.</returns>
    public bool Started(LaunchId launch) => true;

    /// <summary>Whether the launch's session has the hook that says when a turn ended, so a message can wait for it.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>False when it has none.</returns>
    public bool ReportsTurnEnds(LaunchId launch) => false;

    /// <summary>When the launch's session last stopped on an API error: the StopFailure hook's file, gone again once a new prompt starts a turn.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>When the turn failed, or null.</returns>
    public DateTimeOffset? TurnFailedAt(LaunchId launch);

    /// <summary>When the launch's session last stopped on a usage or billing limit (the StopFailure hook's file says 'limit'); a new prompt deletes it.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>When the turn stopped on the limit, or null.</returns>
    public DateTimeOffset? TurnLimitAt(LaunchId launch) => null;

    /// <summary>The launch's note.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>The note, or null.</returns>
    public LaunchSessionNote? SessionNote(LaunchId launch) => null;

    /// <summary>When the launch's session last started a turn from a prompt (a skill launch's UserPromptSubmit hook touches the file). Null for a launch that has none, which is every launch but a skill block's.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>When it was touched, or null.</returns>
    public DateTimeOffset? PromptedAt(LaunchId launch) => null;

    /// <summary>
    /// When the owner last prompted the launch's session. A background task's notice or another session's message moves only <see cref="PromptedAt"/>, and answers nothing (issue 5956).
    /// A session started before its hook told the two apart has only the one file, so this is <see cref="PromptedAt"/> there.
    /// </summary>
    /// <param name="launch">The launch.</param>
    /// <returns>When it was, or null.</returns>
    public DateTimeOffset? OwnerPromptedAt(LaunchId launch) => PromptedAt(launch);

    /// <summary>Says which line Sindri types into the session by itself, before it types it: the prompt hook then marks no prompt of the owner.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="line">The line.</param>
    public void SindriTypes(LaunchId launch, string line)
    {
    }

    /// <summary>Removes the brief written for an earlier text and, with a <paramref name="context"/>, writes the one for this text: the prompt hook prints it when the
    /// prompt is exactly <paramref name="prompt"/>. A brief that can't be written is left out and holds nothing back.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="prompt">The text Sindri types, or the first message.</param>
    /// <param name="context">The brief, or null for a text that brings none.</param>
    /// <returns>True when a brief was written.</returns>
    public bool Brief(LaunchId launch, string prompt, string? context) => false;

    /// <summary>Whether the prompt hook has not taken the launch's last brief: the text never came, or came changed.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>True while the file is there.</returns>
    public bool BriefWaits(LaunchId launch) => false;

    /// <summary>Whether a tool call is running in the launch's session: the PreToolUse hook's file, deleted when the call returns or fails and when the turn ends.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>True while the marker exists.</returns>
    public bool ToolRunning(LaunchId launch);

    /// <summary>Whether the session's last turn ended with background work of its own still running (a command, a subagent): it waits for that work and is not idle.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>True while the Stop hook's marker is there.</returns>
    public bool BackgroundRunning(LaunchId launch);

    /// <summary>Since when the session has waited for background work of its own: the time of the first turn end that left it, with no tool call since (issue 6245).</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>The time, or null when it does not wait.</returns>
    public DateTimeOffset? BackgroundSince(LaunchId launch) => null;

    /// <summary>Since when background work of its own runs in a session whose turn is over. A prompt or a tool call says that the agent goes on, and then it is null.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>The time, or null.</returns>
    public DateTimeOffset? OwnWorkSince(LaunchId launch) => BackgroundRunning(launch) && TurnEndedAt(launch) is not null ? BackgroundSince(launch) : null;

    /// <summary>Whether a person holds the launch's session (PR 7): the engine marks a graph node's launch from its takeover until its handback, and the idle sweep leaves it alone.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>True while the marker exists.</returns>
    public bool TakenOver(LaunchId launch) => false;

    /// <summary>Whether a 'run_skill' node's session waits on its owner (#4915): its last turn ended on a question or with no finished result. The idle sweep leaves it alone; the node's timeout still runs.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>True while the marker exists.</returns>
    public bool OwnerWaiting(LaunchId launch) => false;

    /// <summary>The lock <paramref name="launch"/>'s test run is queued for, from its wait file.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>The wait, or null when it has no readable wait file.</returns>
    public LaunchLockWait? LockWait(LaunchId launch) => null;

    /// <summary>The launches that have a capture rule or a reported-id file on disk.</summary>
    /// <returns>Their ids, each once.</returns>
    public IReadOnlyList<LaunchId> Launches();
}

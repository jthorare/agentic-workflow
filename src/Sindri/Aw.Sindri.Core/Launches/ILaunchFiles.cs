using Aw.Kernel;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Launches;

/// <summary>
/// The launcher-owned per-launch files (API spec §8.1, launcher L-9; port, so a slice never touches the disk): the secret's hash, the capture rule
/// and the id the hook reported. The files are deleted with the session, and a start-up sweep removes what a dead launch left.
/// </summary>
public interface ILaunchFiles
{
    /// <summary>Checks a call's secret against the launch's stored hash (a constant-time compare).</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="secret">The secret the call carried.</param>
    /// <returns>Success, or SND-AUTH-003 when the launch has no stored hash (never launched, or ended) or the secret doesn't match.</returns>
    public Result<Unit> Verify(LaunchId launch, LaunchSecret secret);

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

    /// <summary>Records that the proxy could not authorize this launch's quota reservation.</summary>
    public void MarkQuotaRefused(LaunchId launch) { }

    /// <summary>Whether the proxy stopped this launch because quota could not be read.</summary>
    public bool QuotaRefused(LaunchId launch) => false;

    /// <summary>Records that the owner paused this launch at the daily cap, so no other agent takes it over by itself; or takes that back.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="paused">True to pause.</param>
    public void MarkQuotaPaused(LaunchId launch, bool paused)
    {
    }

    /// <summary>Whether the owner paused this launch at the daily cap.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>True while the pause stands.</returns>
    public bool QuotaPaused(LaunchId launch) => false;

    /// <summary>Asks for the launch's work to continue on another agent.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="pick">The agent and model a person picked, or null to let Sindri take the other agent. A later request replaces an earlier one.</param>
    /// <returns>False when no such launch is open.</returns>
    public bool RequestSwitch(LaunchId launch, SwitchPick? pick = null) => false;

    /// <summary>What the standing request picked.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>The pick, or null when no request stands or it names no agent.</returns>
    public SwitchPick? SwitchPicked(LaunchId launch) => null;

    /// <summary>Takes a standing request back.</summary>
    /// <param name="launch">The launch.</param>
    public void CancelSwitch(LaunchId launch)
    {
    }

    /// <summary>Whether a continuation on another agent was asked for.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>True while the request stands.</returns>
    public bool SwitchRequested(LaunchId launch) => false;

    /// <summary>Whether the launch has files here: it was started and has not ended.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>True while it is open.</returns>
    public bool IsOpen(LaunchId launch) => false;

    /// <summary>Notes a node launch's agent and worktree; the first note stands.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="agent">The agent's id.</param>
    /// <param name="worktree">The worktree.</param>
    public void NoteSession(LaunchId launch, string agent, string worktree)
    {
    }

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

    /// <summary>Since when the tool call in flight runs: the time of the PreToolUse hook's file (issue 6245). A later tool call of the same session starts it again.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>The time, or null when no tool call runs.</returns>
    public DateTimeOffset? ToolRunningSince(LaunchId launch) => null;

    /// <summary>Since when the session has waited for background work of its own: the time of the first turn end that left it, with no tool call since (issue 6245).</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>The time, or null when it does not wait.</returns>
    public DateTimeOffset? BackgroundSince(LaunchId launch) => null;

    /// <summary>Since when background work of its own runs in a session whose turn is over. A prompt or a tool call says that the agent goes on, and then it is null.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>The time, or null.</returns>
    public DateTimeOffset? OwnWorkSince(LaunchId launch) => BackgroundRunning(launch) && TurnEndedAt(launch) is not null ? BackgroundSince(launch) : null;

    /// <summary>The ledger sequence of the launch's waiting line.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>The sequence; null when nothing was recorded.</returns>
    public long? WaitingNoted(LaunchId launch) => null;

    /// <summary>Records that sequence, or with null forgets it (a launch with no files directory is left alone).</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="sequence">The sequence.</param>
    public void MarkWaitingNoted(LaunchId launch, long? sequence)
    {
    }

    /// <summary>Whether a person holds the launch's session (PR 7): the engine marks a graph node's launch from its takeover until its handback, and the idle sweep leaves it alone.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>True while the marker exists.</returns>
    public bool TakenOver(LaunchId launch) => false;

    /// <summary>Marks the launch's session as held by a person, or frees it (a launch with no files directory is left alone).</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="taken">True from a takeover, false from the handback.</param>
    public void MarkTakenOver(LaunchId launch, bool taken)
    {
    }

    /// <summary>Whether a 'run_skill' node's session waits on its owner (#4915): its last turn ended on a question or with no finished result. The idle sweep leaves it alone; the node's timeout still runs.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>True while the marker exists.</returns>
    public bool OwnerWaiting(LaunchId launch) => false;

    /// <summary>Marks the launch's session as waiting on its owner, or no longer waiting (a launch with no files directory is left alone).</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="waiting">True when a turn ended waiting on the owner, false when a later turn did not.</param>
    public void MarkOwnerWaiting(LaunchId launch, bool waiting)
    {
    }

    /// <summary>The lock <paramref name="launch"/>'s test run is queued for, from its wait file.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>The wait, or null when it has no readable wait file.</returns>
    public LaunchLockWait? LockWait(LaunchId launch) => null;

    /// <summary>When the idle sweep sent the launch's session its one re-prompt.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>When it was sent, or null when it has not been.</returns>
    public DateTimeOffset? NudgedAt(LaunchId launch);

    /// <summary>Records that the launch's session was sent its re-prompt (a launch with no files directory is left alone).</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="at">When it was sent.</param>
    public void MarkNudged(LaunchId launch, DateTimeOffset at);

    /// <summary>When the idle sweep reminded the session that waits for background work, or null.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>The time.</returns>
    public DateTimeOffset? RemindedAt(LaunchId launch);

    /// <summary>Records that reminder.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="at">When.</param>
    public void MarkReminded(LaunchId launch, DateTimeOffset at);

    /// <summary>Deletes the launch's hash, capture rule and reported-id files; whatever is already gone is fine.</summary>
    /// <param name="launch">The launch.</param>
    public void Forget(LaunchId launch);

    /// <summary>Keeps a lost launch's secret hash aside, where <see cref="Verify"/> no longer accepts it (issue 6385). Call it before <see cref="Forget"/>.</summary>
    /// <param name="launch">The launch.</param>
    public void Retire(LaunchId launch)
    {
    }

    /// <summary>Whether the secret is the one of a retired launch.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="secret">The secret the call carried.</param>
    /// <returns>True when it matches the hash that <see cref="Retire"/> kept.</returns>
    public bool VerifyRetired(LaunchId launch, LaunchSecret secret) => false;

    /// <summary>Puts a retired launch's hash back, so <see cref="Verify"/> accepts its secret again.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>False when nothing was retired.</returns>
    public bool Restore(LaunchId launch) => false;

    /// <summary>The launches that have a capture rule or a reported-id file on disk.</summary>
    /// <returns>Their ids, each once.</returns>
    public IReadOnlyList<LaunchId> Launches();

    /// <summary>The launches that have a session home, even with no capture rule or id file: a live Seatbelt launch has only that until its first report.</summary>
    /// <returns>Their ids, each once.</returns>
    public IReadOnlyList<LaunchId> SessionHomeLaunches();

    /// <summary>Removes the capture rules and id files older than <paramref name="olderThan"/> whose launch has no live session (the launcher service's start-up sweep).</summary>
    /// <param name="now">The time now.</param>
    /// <param name="olderThan">How old a file must be.</param>
    /// <param name="live">Whether a launch has a live session.</param>
    /// <returns>How many files were removed.</returns>
    public int SweepStale(DateTimeOffset now, TimeSpan olderThan, Func<LaunchId, bool> live);
}

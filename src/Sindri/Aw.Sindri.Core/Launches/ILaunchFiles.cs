using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Launches;

/// <summary>
/// The launcher-owned per-launch files (API spec §8.1, launcher L-9; port, so a slice never touches the disk): the secret's hash, the capture rule
/// and the id the hook reported. The files are deleted with the session, and a start-up sweep removes what a dead launch left.
/// </summary>
public interface ILaunchFiles : ILaunchProxyFiles, ILaunchSignals
{
    /// <summary>Whether the proxy stopped this launch because quota could not be read.</summary>
    public bool QuotaRefused(LaunchId launch) => false;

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

    /// <summary>Notes a node launch's agent and worktree; the first note stands.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="agent">The agent's id.</param>
    /// <param name="worktree">The worktree.</param>
    public void NoteSession(LaunchId launch, string agent, string worktree)
    {
    }

    /// <summary>Since when the tool call in flight runs: the time of the PreToolUse hook's file (issue 6245). A later tool call of the same session starts it again.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>The time, or null when no tool call runs.</returns>
    public DateTimeOffset? ToolRunningSince(LaunchId launch) => null;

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

    /// <summary>Marks the launch's session as held by a person, or frees it (a launch with no files directory is left alone).</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="taken">True from a takeover, false from the handback.</param>
    public void MarkTakenOver(LaunchId launch, bool taken)
    {
    }

    /// <summary>Marks the launch's session as waiting on its owner, or no longer waiting (a launch with no files directory is left alone).</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="waiting">True when a turn ended waiting on the owner, false when a later turn did not.</param>
    public void MarkOwnerWaiting(LaunchId launch, bool waiting)
    {
    }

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

    /// <summary>Keeps a lost launch's secret hash aside, where <see cref="ILaunchSecretVerifier.Verify"/> no longer accepts it (issue 6385). Call it before <see cref="Forget"/>.</summary>
    /// <param name="launch">The launch.</param>
    public void Retire(LaunchId launch)
    {
    }

    /// <summary>Whether the secret is the one of a retired launch.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="secret">The secret the call carried.</param>
    /// <returns>True when it matches the hash that <see cref="Retire"/> kept.</returns>
    public bool VerifyRetired(LaunchId launch, LaunchSecret secret) => false;

    /// <summary>Puts a retired launch's hash back, so <see cref="ILaunchSecretVerifier.Verify"/> accepts its secret again.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>False when nothing was retired.</returns>
    public bool Restore(LaunchId launch) => false;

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

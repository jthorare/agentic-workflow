using Aw.Sindri.Core.Graph.Timers;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.SweepLostSessions;

/// <summary>What the idle sweep reads about one Step session: the hooks' marker files and the collector's snapshot, as one <see cref="IdleInputs"/>, whether it waits on a timer, and the record that it was sent its re-prompt.</summary>
/// <param name="files">The per-launch files: the turn markers, the tool-running marker and the nudged marker.</param>
/// <param name="snapshot">The collector's latest pass.</param>
/// <param name="timers">The workflow timers, when wired.</param>
/// <param name="messages">The messages typed into a session or kept for it, when wired.</param>
internal sealed class IdleReads(ILaunchFiles files, ISessionSnapshot snapshot, IWorkflowTimers? timers = null, ISessionMessages? messages = null)
{
    private static readonly TimeSpan _freshSnapshot = TimeSpan.FromMinutes(1);

    /// <summary>What is known about the launch's session at <paramref name="now"/>.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="now">The time now.</param>
    /// <returns>The inputs of <see cref="IdleRules.Decide"/>.</returns>
    public IdleInputs Read(LaunchId launch, DateTimeOffset now) =>
        new(now, files.TurnEndedAt(launch), files.TurnFailedAt(launch), SnapshotIdleSince(launch, now), files.ToolRunning(launch), Sent(launch), files.BackgroundRunning(launch)) { Delivered = messages?.DeliveredAt(launch) };

    /// <summary>Whether the launch's session waits on an armed timer of its own.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>False when there is no timer store or it can't be read.</returns>
    public async ValueTask<bool> TimerArmed(LaunchId launch, CancellationToken cancellationToken) =>
        timers is not null && await timers.IsArmedFor(launch, cancellationToken).ConfigureAwait(false) is { IsError: false, Value: true };

    /// <summary>Whether a kept message waits for the launch's session or is being sent to it.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True when one does, and when that can't be read; false when no message store is wired.</returns>
    public async ValueTask<bool> MessageWaits(LaunchId launch, CancellationToken cancellationToken) =>
        messages is not null && await messages.Waiting(launch, cancellationToken).ConfigureAwait(false);

    /// <summary>Whether the launch's session stopped on a usage limit, where no prompt helps.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>True until a new prompt starts a turn.</returns>
    public bool Limited(LaunchId launch) => files.TurnLimitAt(launch) is not null;

    /// <summary>Records that the launch's session was sent its re-prompt or reminder.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="now">The time now.</param>
    /// <param name="background">True when it was the reminder to a session that waits for background work, which is recorded apart from the re-prompt.</param>
    public void Nudged(LaunchId launch, DateTimeOffset now, bool background)
    {
        if (background)
        {
            files.MarkReminded(launch, now);
        }
        else
        {
            files.MarkNudged(launch, now);
        }
    }

    // The one message this session's kind of idle already got.
    private DateTimeOffset? Sent(LaunchId launch) => files.BackgroundRunning(launch) ? files.RemindedAt(launch) : files.NudgedAt(launch);

    // When the collector's latest pass saw the launch's session turn idle, from a state it read (Claude's own record or a hook file), never the transcript estimate; null while it works, is unknown or the pass is old.
    private DateTimeOffset? SnapshotIdleSince(LaunchId launch, DateTimeOffset now) =>
        snapshot.Current is { } current && now - current.ObservedAt <= _freshSnapshot
            && current.Sessions.FirstOrDefault(s => s.LaunchId == launch) is { State: SessionState.Idle, Estimated: false } seen
                ? seen.Since
                : null;
}

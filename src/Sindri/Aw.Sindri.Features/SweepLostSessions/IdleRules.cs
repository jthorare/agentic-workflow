using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.SweepLostSessions;

/// <summary>The idle sweep's decision for one Step session. Pure: the time comes in through <see cref="IdleInputs.Now"/>.</summary>
public static class IdleRules
{
    /// <summary>Whether the session's turn is over, as far as anything says: <see cref="Decide"/> leaves every other session alone.</summary>
    /// <param name="inputs">What is known about it.</param>
    /// <returns>False while it works or nothing is known.</returns>
    public static bool TurnOver(IdleInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        return !inputs.ToolRunning && (inputs.TurnEnded ?? inputs.TurnFailed ?? inputs.SnapshotIdleSince) is not null;
    }

    /// <summary>
    /// Decides what to do with the session. A tool call in flight is never touched. One that waits for its own background work is reminded once after <paramref name="stalledAfter"/> and never ended. A turn that ended with a report missing (Stop) ends the session after <see cref="LaunchRules.IdleAfter"/>. A turn an API error
    /// ended (StopFailure) is nudged once after <see cref="LaunchRules.IdleAfter"/>; a session with no hook marker that the collector's snapshot sees idle counts as nudged after <paramref name="stalledAfter"/>, with nothing typed. A nudged session
    /// that is still idle <paramref name="stalledAfter"/> after the nudge (or after a newer idle, if it worked and went idle again) ends. A session that works again has no idle-since, so its clock starts over. A card's agent with an unreported skill (<see cref="IdleInputs.Unreported"/>) is nudged after a turn that ended too.
    /// </summary>
    /// <param name="inputs">What is known about it.</param>
    /// <param name="stalledAfter">How long a session may sit idle with no hook marker, or after the nudge, before it is nudged or ended.</param>
    /// <returns>The action.</returns>
    public static IdleAction Decide(IdleInputs inputs, TimeSpan stalledAfter)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        // why: a message that was just typed in starts the idle time over, also while the old turn-ended mark is still there (issue 6030)
        if (inputs.ToolRunning || (inputs.Delivered is { } delivered && inputs.Now - delivered < LaunchRules.IdleAfter))
        {
            return IdleAction.None;
        }

        if (inputs.BackgroundRunning)
        {
            return Waiting(inputs, stalledAfter);
        }

        if (inputs.TurnFailed is null && inputs.TurnEnded is { } ended)
        {
            return Ended(inputs, ended, stalledAfter);
        }

        return inputs.TurnFailed is { } failed
            ? Stalled(inputs, failed, LaunchRules.IdleAfter, stalledAfter)
            : inputs.SnapshotIdleSince is { } idle ? Stalled(inputs, idle, stalledAfter, stalledAfter) : IdleAction.None;
    }

    // why: it waits for its own work (issue 6198), so it is never ended here; a forgotten server would keep it waiting, so it is reminded once
    private static IdleAction Waiting(IdleInputs inputs, TimeSpan stalledAfter) =>
        inputs.Nudged is null && inputs.TurnEnded is { } ended && inputs.Now - ended >= stalledAfter ? IdleAction.Nudge : IdleAction.None;

    // A turn that ended with no error: a Step's agent had its chance to report, a card's agent is nudged first.
    private static IdleAction Ended(IdleInputs inputs, DateTimeOffset ended, TimeSpan stalledAfter) =>
        inputs.Unreported ? Stalled(inputs, ended, LaunchRules.IdleAfter, stalledAfter)
            : LaunchRules.IdleTurn(ended, inputs.Now) ? IdleAction.End : IdleAction.None;

    // A session idle since idle: nudged once when firstAfter has passed, then ended when stalledAfter has passed since the later of the nudge and its latest idle.
    private static IdleAction Stalled(IdleInputs inputs, DateTimeOffset idle, TimeSpan firstAfter, TimeSpan stalledAfter)
    {
        if (inputs.Nudged is not { } nudged)
        {
            return inputs.Now - idle >= firstAfter ? IdleAction.Nudge : IdleAction.None;
        }

        return inputs.Now - (idle > nudged ? idle : nudged) >= stalledAfter ? IdleAction.End : IdleAction.None;
    }
}

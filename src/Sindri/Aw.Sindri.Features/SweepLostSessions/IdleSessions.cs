using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.SweepLostSessions;

/// <summary>
/// The idle sweep over the Step sessions this process tracks, one <see cref="IdleRules.Decide"/> each. A session whose Stop hook says the turn ended <see cref="LaunchRules.IdleAfter"/> ago ends as idle: the agent has
/// nothing more to do and never reported, and its wrap still beats, so the silence sweep never sees it. A session an API error stopped (StopFailure) is typed one re-prompt first and ends as idle only if it stays idle;
/// a session with no hook marker that the collector's snapshot has seen idle for <see cref="LaunchRules.StalledAfter"/> (a state read from Claude's own record, never the transcript guess) gets nothing typed, since nothing shows it would read it, and ends the same way. A tool call in flight
/// is never touched, and a session whose turn ended with background work still running (issue 6198) is reminded once after <see cref="LaunchRules.StalledAfter"/> and never ended: its Step's own time limit ends one that never finishes. A prompt or a tool call deletes the hook's files, so a session that works again starts the clock over. A Step a person took over (the takeover pauses its timer), or one whose instance can't be read
/// right now, is left alone.
/// </summary>
/// <param name="liveness">The launches this process tracks.</param>
/// <param name="session">The session events.</param>
/// <param name="clock">The time.</param>
/// <param name="hosted">The sessions a host keeps without a wrap.</param>
/// <param name="nudges">Types the one re-prompt into a session.</param>
/// <param name="reads">What is known about a session: the hooks' markers and the collector's snapshot.</param>
/// <param name="takeovers">Whether a person holds the Step.</param>
internal sealed class IdleSessions(LaunchLiveness liveness, LaunchSessionEvents session, TimeProvider clock, IHostedSessions hosted, ISessionNudges nudges, IdleReads reads, StepTakeovers takeovers) : IIdleSessions
{
    private const string Reprompt = "Your last response failed with an error. Redo the work for this Step and report it with `sindri workflow complete`.";

    private const string Reminder = "Your turn ended while background work still runs. If you are waiting for it, do nothing. If the work for this Step is done, report it with `sindri workflow complete`.";

    public async ValueTask<int> Sweep(CancellationToken cancellationToken)
    {
        var ended = 0;
        var now = clock.GetUtcNow();
        foreach (var launch in liveness.Active())
        {
            var inputs = reads.Read(launch, now);
            var action = IdleRules.Decide(inputs, LaunchRules.StalledAfter);
            // why: a session waiting on its own timer is not idle (issue 5555); one something is typing into is not nudged, and stays due for the next sweep (issue 5823)
            if (action == IdleAction.None || (action == IdleAction.Nudge && nudges.Busy(launch)) || await takeovers.Held(launch, cancellationToken).ConfigureAwait(false)
                || await reads.TimerArmed(launch, cancellationToken).ConfigureAwait(false))
            {
                continue;
            }

            if (action == IdleAction.Nudge)
            {
                await Nudge(launch, inputs, now, cancellationToken).ConfigureAwait(false);
            }
            else if (await End(launch, cancellationToken).ConfigureAwait(false))
            {
                ended++;
            }
        }

        return ended;
    }

    // why: both texts send a Step's agent to its workflow, which a woken session has none of: it is only counted, and ends StalledAfter later.
    // One that is to report its column's skill never gets here: IdleCardAgents reminds it in its own words
    private async ValueTask Nudge(LaunchId launch, IdleInputs inputs, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // why: only a finished or failed turn shows that the agent reads what is typed; without one a line and its Enter could answer whatever it asks
        if ((inputs.TurnEnded ?? inputs.TurnFailed) is not null && !await takeovers.Woken(launch, cancellationToken).ConfigureAwait(false))
        {
            _ = await nudges.Send(launch, inputs.BackgroundRunning ? Reminder : Reprompt, cancellationToken).ConfigureAwait(false);   // a host that can't type still counts as nudged
        }

        reads.Nudged(launch, now, inputs.BackgroundRunning);
    }

    private async ValueTask<bool> End(LaunchId launch, CancellationToken cancellationToken)
    {
        var woken = await takeovers.Woken(launch, cancellationToken).ConfigureAwait(false);
        if (!await session.EndIfIdle(launch, ct => StillIdle(launch, ct), cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        hosted.Forget(launch);
        if (woken)
        {
            await takeovers.Stop(launch, cancellationToken).ConfigureAwait(false);   // no run ends it: this frees its memory
        }

        return true;
    }

    // why: the end is recorded seconds after the decision, and a message may have arrived or been kept meanwhile (issue 6030). The queue is read first: a message leaves it only after its
    // delivery time is noted, so one of the two reads sees it.
    private async ValueTask<bool> StillIdle(LaunchId launch, CancellationToken cancellationToken) =>
        !await reads.MessageWaits(launch, cancellationToken).ConfigureAwait(false) && !nudges.Busy(launch)
            && IdleRules.Decide(reads.Read(launch, clock.GetUtcNow()), LaunchRules.StalledAfter) == IdleAction.End;
}

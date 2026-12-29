namespace Aw.RemoteLink.Core;

/// <summary>
/// The race after a return or a changed network. The old link is asked as always. When it has not answered within <see cref="LinkRules.ReturnPatience"/>, a
/// reconnect's dial starts beside it: the same key, host key pin and install id check, and no pairing. The first that answers stays; the other is closed
/// before the keeper goes on, so at most one of them is ever watched. A return or a changed network during the race gives up a dial that runs and
/// starts another: what runs over the old network may never answer.
/// </summary>
internal sealed partial class LinkKeeper
{
    // Null: the old link answered and stays.
    private async ValueTask<WatchEnd?> Race(LiveLink live, Task<string> dropped, CancellationToken stop)
    {
        var round = box.Round;
        _dialRound = round;
        var asking = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var asked = Probe(live, asking.Token).AsTask();
        var racers = new Racers(asked, dropped);
        try
        {
            await Run(racers, stop).ConfigureAwait(false);
            if (racers.Won is { } won)
            {
                // The old link goes before anyone is told the new port.
                live.Release();
                box.Prove(won.LocalPort, won.Round);
                _attempt = 0;
                return new WatchEnd(Final: null, string.Empty, Next: won);
            }

            var probe = asked.IsCompleted ? await asked.ConfigureAwait(false) : ProbeResult.Bad;
            return OldSaid(probe, live, round, racers);
        }
        finally
        {
            SetAside(asked, asking);
            if (racers.Dial is { } dial)
            {
                await dial.Close().ConfigureAwait(false);
            }
        }
    }

    // The timer's look at the link, which a return or a changed network gives up: what it was asked over may never answer, so the race asks again.
    // Null: it was given up.
    private async ValueTask<ProbeResult?> ProbeUnlessMoved(LiveLink live, int round, CancellationToken stop)
    {
        var again = KickFromHere();
        var asking = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var asked = Probe(live, asking.Token).AsTask();
        try
        {
            if (await MovedBefore(round, stop, asked).ConfigureAwait(false))
            {
                return null;
            }

            // why: the wait above took the kick of a "check now" that came after this check began, so that check is asked for again
            if (again.IsCompleted)
            {
                Wake();
            }

            return await asked.ConfigureAwait(false);
        }
        finally
        {
            SetAside(asked, asking);
        }
    }

    // The kick that a "check now" from here on sets. One that is set already is taken: the check that begins now answers it, so a "check now" and
    // the timer that are due together make one check and at most one miss.
    private Task KickFromHere()
    {
        var kick = Volatile.Read(ref _kick);
        if (kick.Task.IsCompleted)
        {
            _ = Interlocked.CompareExchange(ref _kick, NewKick(), kick);
        }

        return Volatile.Read(ref _kick).Task;
    }

    // Only the keeper's own flow gives a check up, so the two steps don't race.
    private void SetAside(Task check, CancellationTokenSource asking) => Volatile.Write(ref _givenUp, Task.WhenAll(_givenUp, GiveUp(check, asking)));

    // Cancels a check and doesn't wait for it: one that ignores that must hold up nothing. Whatever it ends with is dropped.
    private static async Task GiveUp(Task check, CancellationTokenSource asking)
    {
        await asking.CancelAsync().ConfigureAwait(false);
        await check.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        asking.Dispose();
    }

    // Goes on until the old link has said something or a new one is up. The patience is waited for once; a later round dials without it.
    private async ValueTask Run(Racers racers, CancellationToken stop)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var late = Task.Delay(LinkRules.ReturnPatience, environment.Clock, wait.Token);
        var waited = false;
        while (!racers.OldIsDone && !racers.TakeWinner())
        {
            var moved = await MovedBefore(_dialRound, stop, racers.Ends(waited ? null : late)).ConfigureAwait(false);
            var due = !waited && late.IsCompletedSuccessfully;
            waited |= due;
            await Decide(racers, due || (moved && waited), moved, stop).ConfigureAwait(false);
        }

        await wait.CancelAsync().ConfigureAwait(false);
    }

    // After one wait of the race: a new dial, or a round that needs none because the patience still runs.
    private async ValueTask Decide(Racers racers, bool dial, bool moved, CancellationToken stop)
    {
        if (racers.OldIsDone)
        {
            return;
        }

        if (dial)
        {
            await DialBeside(racers, stop).ConfigureAwait(false);
        }
        else if (moved)
        {
            _dialRound = box.Round;
        }
    }

    // One dial at a time, and never one that starts with the app off the screen: the next return starts it.
    private async ValueTask DialBeside(Racers racers, CancellationToken stop)
    {
        if (racers.Dial is { } before)
        {
            racers.Dial = null;
            await before.Close().ConfigureAwait(false);
        }

        _dialRound = box.Round;
        if (!box.Suspended)
        {
            racers.Dial = new RaceDial(token => Redial(token).AsTask(), stop);
        }
    }

    // What the old link's answer means when no new one is up. A dial that goes on as the first try of the reconnect is taken out of the race.
    private WatchEnd? OldSaid(ProbeResult probe, LiveLink live, int round, Racers racers)
    {
        if (probe == ProbeResult.Good)
        {
            box.Prove(live.LocalPort, round);
            _attempt = 0;
            return null;
        }

        if (Final(probe) is { } end)
        {
            return end;
        }

        // A dial that failed while the old link was still asked is no try: the first one after this has no wait.
        return new WatchEnd(Final: null, NothingAnswered, Returned: !box.Suspended, Dial: racers.HandOver());
    }

    // Waits for one of the tasks, or for a return or a changed network after the round with the app on the screen. True: the round has moved.
    private async ValueTask<bool> MovedBefore(int round, CancellationToken stop, params Task[] ends)
    {
        while (true)
        {
            var kick = Volatile.Read(ref _kick);
            stop.ThrowIfCancellationRequested();
            if (box.Round != round && !box.Suspended)
            {
                return true;
            }

            if (Array.Exists(ends, static end => end.IsCompleted))
            {
                return false;
            }

            _ = await Task.WhenAny([.. ends, kick.Task]).WaitAsync(stop).ConfigureAwait(false);
            if (kick.Task.IsCompleted)
            {
                _ = Interlocked.CompareExchange(ref _kick, NewKick(), kick);
            }
        }
    }
}

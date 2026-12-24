using System.Security.Cryptography;

namespace Aw.RemoteLink.Core;

/// <summary>The new link after a drop: the growing wait between tries, and what a locked phone and a refused key do to them.</summary>
internal sealed partial class LinkKeeper
{
    // What a dial answers when a locked phone gave it no key: no try was made.
    private static readonly DialOutcome _noKeyWhileLocked = DialOutcome.Stop(LinkFailure.Other, "locked");

    private async ValueTask<LiveLink?> Reconnect(WatchEnd end, CancellationToken stop)
    {
        var (why, dial, atOnce) = (end.Detail, end.Dial, end.Returned);
        _dialRound = dial is null ? box.Round : _dialRound;
        _fresh = false;
        while (true)
        {
            var outcome = await Try(why, dial, atOnce, stop).ConfigureAwait(false);
            (dial, atOnce) = (null, false);
            if (outcome is null || ReferenceEquals(outcome, _noKeyWhileLocked))
            {
                await Again(outcome, stop).ConfigureAwait(false);
                atOnce = true;
                continue;
            }

            if (outcome.Live is { } live)
            {
                box.Prove(live.LocalPort, live.Round);
                return live;
            }

            if (Over(outcome) is { } last)
            {
                box.Set(last);
                return null;
            }

            why = outcome.Detail;

            // The try right after a return or a changed network doesn't count: the waits start over behind it.
            (_attempt, _fresh) = (_fresh ? 0 : _attempt, false);
        }
    }

    // The next try is made at once and counts anew: after the return when the phone was locked, or for the network as it is now.
    private async ValueTask Again(DialOutcome? locked, CancellationToken stop)
    {
        if (locked is not null)
        {
            await Returned(stop).ConfigureAwait(false);
            _refused = 0;
        }

        (_attempt, _fresh) = (0, true);
    }

    // The loop has a bound: after the tries run out, or the key was refused too often, the link is lost, with the last cause. A later Connect or Resume starts again.
    private LinkState? Over(DialOutcome failed)
    {
        if (!LinkRules.Retries(failed.Failure ?? LinkFailure.Other, _attempt))
        {
            return failed.ToState();
        }

        return _attempt >= environment.ReconnectTries || _refused >= RefusedTries ? LinkState.Failed(LinkFailure.ConnectionLost, failed.Detail) : null;
    }

    // One try: the wait, unless there is none, then the dial. Null: the dial was given up for a new one.
    private async ValueTask<DialOutcome?> Try(string? why, RaceDial? running, bool atOnce, CancellationToken stop)
    {
        _attempt++;
        box.Set(LinkState.Reconnecting(_attempt, why));
        if (running is null)
        {
            // A return or a changed network ends the wait: what failed before it says nothing about now.
            if (!atOnce && await Pause(LinkRules.Backoff(_attempt), stop).ConfigureAwait(false))
            {
                (_attempt, _fresh) = (1, true);
                box.Set(LinkState.Reconnecting(_attempt, why));
            }

            var paced = _fresh;
            running = new RaceDial(token => Redial(paced, token).AsTask(), stop);
        }

        return await Follow(running, stop).ConfigureAwait(false);
    }

    // Null: the network changed, or the app came back, while the dial ran, so it was given up.
    private async ValueTask<DialOutcome?> Follow(RaceDial dial, CancellationToken stop)
    {
        var taken = false;
        try
        {
            if (await MovedBefore(_dialRound, stop, dial.Outcome).ConfigureAwait(false) && dial.Live is null)
            {
                return null;
            }

            var outcome = await dial.Outcome.ConfigureAwait(false);
            taken = true;
            return outcome;
        }
        finally
        {
            if (taken)
            {
                dial.Dispose();
            }
            else
            {
                await dial.Close().ConfigureAwait(false);
            }
        }
    }

    // A locked phone gives no key. With the app off the screen that is no failed try: the reconnect waits for the return.
    // With the app on the screen a refusal is one failed try, and only so many of them in a row are made.
    // A paced dial is one a return or a changed network asked for.
    private async ValueTask<DialOutcome> Redial(bool paced, CancellationToken stop)
    {
        _dialRound = box.Round;
        if (paced)
        {
            await Gap(stop).ConfigureAwait(false);
        }

        try
        {
            var stored = await ports.Secrets.Load(computer.Id, stop).ConfigureAwait(false);
            var signer = await ports.Keys.KeyFor(computer.Id, stop).ConfigureAwait(false);
            _refused = 0;
            return await dialer.Dial(new DialPlan(SshSignIn.WithKey(signer), MayPair: false, Quiet: true), stored, stop).ConfigureAwait(false);
        }
        catch (CryptographicException refused)
        {
            if (box.Suspended)
            {
                return _noKeyWhileLocked;
            }

            _refused++;
            return DialOutcome.Stop(LinkFailure.Other, KeyRefused(refused));
        }
    }

    // Resume marks the return first and wakes the keeper after it, so the wake is taken before the mark is read.
    private async ValueTask Returned(CancellationToken stop)
    {
        while (true)
        {
            var kick = Volatile.Read(ref _kick);
            if (!box.Suspended)
            {
                return;
            }

            await kick.Task.WaitAsync(stop).ConfigureAwait(false);
            _ = Interlocked.Exchange(ref _kick, NewKick());
        }
    }

    // However often the network changes, such dials begin no closer together than the gap.
    private async ValueTask Gap(CancellationToken stop)
    {
        if (_paced is { } last && LinkRules.DialGap - environment.Clock.GetElapsedTime(last) is var rest && rest > TimeSpan.Zero)
        {
            await Task.Delay(rest, environment.Clock, stop).ConfigureAwait(false);
        }

        _paced = environment.Clock.GetTimestamp();
    }

    // The wait before a try. True: a return or a changed network ended it.
    private async ValueTask<bool> Pause(TimeSpan wait, CancellationToken stop)
    {
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var delay = Task.Delay(wait, environment.Clock, waiting.Token);
        var moved = await MovedBefore(_dialRound, stop, delay).ConfigureAwait(false);
        await waiting.CancelAsync().ConfigureAwait(false);
        return moved;
    }
}

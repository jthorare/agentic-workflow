using System.Security.Cryptography;

namespace Aw.RemoteLink.Core;

/// <summary>The new link after a drop: the growing wait between tries, and what a locked phone and a refused key do to them.</summary>
internal sealed partial class LinkKeeper
{
    // What a dial answers when a locked phone gave it no key, or the app is off the screen: no try was made.
    private static readonly DialOutcome _noKeyWhileLocked = DialOutcome.Stop(LinkFailure.Other, "locked");

    private async ValueTask<LiveLink?> Reconnect(WatchEnd end, CancellationToken stop)
    {
        var (why, dial, atOnce) = (end.Detail, end.Dial, end.Returned);
        (_fresh, _lastTry) = (false, end.LastTry);
        TryBegins();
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
                TryEnded(another: false);
                return live;
            }

            if (Over(outcome) is { } last)
            {
                box.Set(last);
                TryEnded(another: false);
                return null;
            }

            // why: a refused key is the phone's own trouble, and its sentence in the detail says it better than a kind of failure
            (why, _lastTry) = (outcome.Detail, _refused > 0 ? null : outcome.Failure);

            // The try right after a return or a changed network doesn't count: the waits start over behind it.
            (_attempt, _fresh) = (_fresh ? 0 : _attempt, false);
            TryEnded(another: true);
        }
    }

    // The next try is made at once and counts anew: after the return when the phone was locked, or for the network as it is now.
    private async ValueTask Again(DialOutcome? locked, CancellationToken stop)
    {
        if (locked is not null)
        {
            TryEnded(another: true);
            await Returned(stop).ConfigureAwait(false);
            _refused = 0;
        }

        (_attempt, _fresh, _lastTry) = (0, true, null);
    }

    // The loop has a bound: after the tries run out, or the key was refused too often, the link is lost, with the last cause. A later Connect or Resume starts again.
    // A link that keeps trying has only the second bound, and its Sindri that isn't running never counts as past the tries a restart needs.
    private LinkState? Over(DialOutcome failed)
    {
        if (!LinkRules.Retries(failed.Failure ?? LinkFailure.Other, environment.KeepTrying ? 0 : _attempt))
        {
            return failed.ToState();
        }

        return (!environment.KeepTrying && _attempt >= environment.ReconnectTries) || _refused >= RefusedTries
            ? LinkState.Failed(LinkFailure.ConnectionLost, failed.Detail) with { LastTry = _refused > 0 ? null : failed.Failure, KeyUnusable = _refused > 0 }
            : null;
    }

    // One try: the wait, unless there is none, then the dial. Null: the dial was given up for a new one.
    private async ValueTask<DialOutcome?> Try(string? why, RaceDial? running, bool atOnce, CancellationToken stop)
    {
        _attempt++;
        TimeSpan? wait = running is null && !atOnce ? NextWait() : null;
        Announce(why, wait);
        if (running is null)
        {
            // A return or a changed network ends the wait: what failed before it says nothing about now.
            if (wait is { } pause && await Pause(pause, stop).ConfigureAwait(false))
            {
                // why: what a try met before a return or a changed network says nothing about now; a person's ask changes nothing about it
                (_attempt, _fresh) = (1, true);
                if (box.Round != _dialRound)
                {
                    _lastTry = null;
                }

                Announce(why);
            }

            running = new RaceDial(token => Redial(token, () => Announce(why)).AsTask(), stop);
        }

        Volatile.Write(ref _asked, value: null);
        return await Follow(running, stop).ConfigureAwait(false);
    }

    // The wait in front of the try. A link that keeps trying shortens its own by up to a fifth at random.
    private TimeSpan NextWait()
    {
        if (_lastTry == LinkFailure.SindriStarting)
        {
            return LinkRules.StartingRetry;
        }

        return environment.KeepTrying
            ? LinkRules.KeptPause(_attempt) * ((environment.RandomInt?.Invoke(800, 1001) ?? 1000) / 1000d)
            : LinkRules.Backoff(_attempt);
    }

    // why: the state says when the try dials, not how long it is away, so a screen can count down without being told again
    private void Announce(string? why, TimeSpan? wait = null) => box.Set(LinkState.Reconnecting(_attempt, why, _lastTry) with
    {
        KeyUnusable = _refused > 0,
        NextTry = environment.KeepTrying && wait is { } away ? environment.Clock.GetUtcNow() + away : null,
    });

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
    private async ValueTask<DialOutcome> Redial(CancellationToken stop, Action? keyReadAgain = null)
    {
        _dialRound = box.Round;
        await dialer.Pace.Wait(stop).ConfigureAwait(false);
        try
        {
            var stored = await ports.Secrets.Load(computer.Id, stop).ConfigureAwait(false);
            var signer = await ports.Keys.KeyFor(computer.Id, stop).ConfigureAwait(false);

            // why: the app can leave during the wait or the reads before this, a person's "try now" included, and off the screen nothing dials
            if (box.Suspended)
            {
                return _noKeyWhileLocked;
            }

            var blamed = _refused > 0;
            _refused = 0;

            // why: the dial can take long, and until it ends the last word was that the key stood in its way
            if (blamed && !stop.IsCancellationRequested)
            {
                keyReadAgain?.Invoke();
            }

            dialer.Pace.Began();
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

    // The wait before a try. True: a return, a changed network or the person ended it, so the waits start over.
    private async ValueTask<bool> Pause(TimeSpan wait, CancellationToken stop)
    {
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var asked = Volatile.Read(ref _asked) ?? NewKick();
        Volatile.Write(ref _asked, asked);
        var delay = Task.Delay(wait, environment.Clock, waiting.Token);
        var moved = await MovedBefore(_dialRound, stop, delay, asked.Task).ConfigureAwait(false);
        await waiting.CancelAsync().ConfigureAwait(false);
        return moved || asked.Task.IsCompleted;
    }
}

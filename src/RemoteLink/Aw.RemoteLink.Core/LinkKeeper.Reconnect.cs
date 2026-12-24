using System.Security.Cryptography;

namespace Aw.RemoteLink.Core;

/// <summary>The new link after a drop: the growing wait between tries, and what a locked phone and a refused key do to them.</summary>
internal sealed partial class LinkKeeper
{
    private async ValueTask<LiveLink?> Reconnect(WatchEnd end, CancellationToken stop)
    {
        var (why, running, atOnce) = (end.Detail, end.Dial, end.Returned);
        while (true)
        {
            _attempt++;
            var round = box.Round;
            box.Set(LinkState.Reconnecting(_attempt, why));
            var outcome = await Try(running, atOnce, round, stop).ConfigureAwait(false);
            (running, atOnce) = (null, false);
            if (outcome.Live is { } live)
            {
                box.Prove(live.LocalPort, live.Round);
                return live;
            }

            if (!LinkRules.Retries(outcome.Failure ?? LinkFailure.Other, _attempt))
            {
                box.Set(outcome.ToState());
                return null;
            }

            // The loop has a bound: after the tries run out, or the key was refused too often, the link is lost, with the last cause. A later Connect or Resume starts again.
            if (_attempt >= environment.ReconnectTries || _refused >= RefusedTries)
            {
                box.Set(LinkState.Failed(LinkFailure.ConnectionLost, outcome.Detail));
                return null;
            }

            why = outcome.Detail;
        }
    }

    private async ValueTask<DialOutcome> Try(RaceDial? running, bool atOnce, int round, CancellationToken stop)
    {
        if (running is not null)
        {
            using (running)
            {
                return await running.Outcome.ConfigureAwait(false);
            }
        }

        if (!atOnce)
        {
            await Pause(LinkRules.Backoff(_attempt), round, stop).ConfigureAwait(false);
        }

        return await Redial(stop).ConfigureAwait(false);
    }

    // A locked phone gives no key. With the app off the screen that is no failed try: it waits for the return, tries at once, and the waits start over.
    // With the app on the screen a refusal is one failed try, and only so many of them in a row are made.
    private async ValueTask<DialOutcome> Redial(CancellationToken stop)
    {
        while (true)
        {
            try
            {
                var stored = await ports.Secrets.Load(computer.Id, stop).ConfigureAwait(false);
                var signer = await ports.Keys.KeyFor(computer.Id, stop).ConfigureAwait(false);
                _refused = 0;
                return await dialer.Dial(new DialPlan(SshSignIn.WithKey(signer), MayPair: false, Quiet: true), stored, stop).ConfigureAwait(false);
            }
            catch (CryptographicException refused)
            {
                if (!box.Suspended)
                {
                    _refused++;
                    return DialOutcome.Stop(LinkFailure.Other, KeyRefused(refused));
                }
            }

            await Returned(stop).ConfigureAwait(false);
            (_attempt, _refused) = (0, 0);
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

    // The wait before a try. A return or a changed network ends it at once.
    private async ValueTask Pause(TimeSpan wait, int round, CancellationToken stop)
    {
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var delay = Task.Delay(wait, environment.Clock, waiting.Token);
        while (box.Round == round)
        {
            var kick = Volatile.Read(ref _kick);
            if (await Task.WhenAny(delay, kick.Task).ConfigureAwait(false) == delay)
            {
                await delay.ConfigureAwait(false);
                return;
            }

            _ = Interlocked.Exchange(ref _kick, NewKick());
        }

        await waiting.CancelAsync().ConfigureAwait(false);
    }
}

using System.Security.Cryptography;

namespace Aw.RemoteLink.Core;

/// <summary>
/// Keeps one connected link: probes it every 15 seconds and, when it drops, makes a new one with a growing wait. Before each probe it asks who answers
/// (the install id must still be the one the link was made for), and only then sends the credential. A reconnect signs in with the key, never pairs and
/// never uses a password. The wait starts over only after the first good probe of a new link, so a link that drops at once doesn't redial every second.
/// </summary>
internal sealed class LinkKeeper(Computer computer, LinkPorts ports, LinkEnvironment environment, LinkStateBox box, LinkDialer dialer)
{
    /// <summary>How many tries in a row the key may be refused with the app on the screen before the person is told: 30 seconds of waiting.</summary>
    private const int RefusedTries = 5;

    private TaskCompletionSource _kick = NewKick();
    private int _attempt;
    private int _refused;   // tries in a row the key was refused with the app on the screen; a locked phone has it off the screen
    private InstallChange? _change;

    /// <summary>Asks for a probe now (the app came back from the background).</summary>
    internal void Wake() => _ = Volatile.Read(ref _kick).TrySetResult();

    /// <summary>What the person reads when the device's store or key gave a refusal.</summary>
    /// <param name="refused">What the platform threw.</param>
    /// <returns>The sentence.</returns>
    internal static string KeyRefused(Exception refused) => $"This device couldn't use its saved key: {refused.Message}.";

    /// <summary>Keeps the link until the token is cancelled or something only a person can fix happens.</summary>
    /// <param name="first">The link that works now.</param>
    /// <param name="stop">Ends the keeping; whatever the keeper holds is released.</param>
    /// <returns>A task that ends when the keeper has.</returns>
    internal async Task Run(LiveLink first, CancellationToken stop)
    {
        var live = first;
        var ended = false;
        try
        {
            while (true)
            {
                var end = await Watch(live, stop).ConfigureAwait(false);
                live.Release();
                if (end.Final is { } final)
                {
                    box.Set(end.Change is { } change ? LinkState.Failed(change) : LinkState.Failed(final, end.Detail));
                    ended = true;
                    return;
                }

                var next = await Reconnect(end.Detail, stop).ConfigureAwait(false);
                if (next is null)
                {
                    ended = true;
                    return;
                }

                live = next;
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            ended = true;
        }
        finally
        {
            live.Release();
            if (!ended)
            {
                box.Set(LinkState.Failed(LinkFailure.Other, "the link ended unexpectedly"));
            }
        }
    }

    private static TaskCompletionSource NewKick() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private async ValueTask<WatchEnd> Watch(LiveLink live, CancellationToken stop)
    {
        using var watching = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var dropped = live.Session.Dropped(watching.Token);
        try
        {
            return await Watch(live, dropped, stop).ConfigureAwait(false);
        }
        finally
        {
            await watching.CancelAsync().ConfigureAwait(false);
        }
    }

    private async ValueTask<WatchEnd> Watch(LiveLink live, Task<string> dropped, CancellationToken stop)
    {
        var failures = 0;
        while (true)
        {
            var woke = await Wait(dropped, stop).ConfigureAwait(false);
            if (woke == Woke.Dropped)
            {
                return new WatchEnd(Final: null, await dropped.ConfigureAwait(false));
            }

            var round = box.Round;
            var returned = box.WantsProof;
            var probe = await Probe(live, stop).ConfigureAwait(false);
            if (probe == ProbeResult.Good)
            {
                box.Prove(live.LocalPort, round);
            }

            if (Judge(probe, woke == Woke.Kicked && returned, ref failures) is { } end)
            {
                return end;
            }
        }
    }

    // While the app sleeps nothing is probed: an answer then says nothing about the link after the return. A link in doubt is probed without a wait.
    private async ValueTask<Woke> Wait(Task<string> dropped, CancellationToken stop)
    {
        while (true)
        {
            var kick = Volatile.Read(ref _kick);
            if (box.WantsProof && !dropped.IsCompleted)
            {
                _ = Interlocked.Exchange(ref _kick, NewKick());
                return Woke.Kicked;
            }

            var woke = await WaitOnce(dropped, kick.Task, stop).ConfigureAwait(false);
            if (woke == Woke.Kicked)
            {
                _ = Interlocked.Exchange(ref _kick, NewKick());
            }

            if (woke == Woke.Dropped || !box.Suspended)
            {
                return woke;
            }
        }
    }

    private async ValueTask<Woke> WaitOnce(Task<string> dropped, Task kick, CancellationToken stop)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var tick = Task.Delay(box.Suspended ? Timeout.InfiniteTimeSpan : LinkRules.ProbeEvery, environment.Clock, wait.Token);
        var first = await Task.WhenAny(dropped, tick, kick).ConfigureAwait(false);
        await wait.CancelAsync().ConfigureAwait(false);
        stop.ThrowIfCancellationRequested();
        if (first == dropped)
        {
            return Woke.Dropped;
        }

        return first == kick ? Woke.Kicked : Woke.Tick;
    }

    // A good probe starts the failure count and the backoff over. A probe that finds nothing ends the link on the second miss in a row, or at once
    // when the app just came back (a phone that slept keeps a dead session for a while).
    private WatchEnd? Judge(ProbeResult probe, bool returned, ref int failures)
    {
        if (probe == ProbeResult.Good)
        {
            (failures, _attempt) = (0, 0);
            return null;
        }

        if (probe == ProbeResult.ComputerChanged)
        {
            return new WatchEnd(LinkFailure.ComputerChanged, "another Sindri answers", _change);
        }

        if (probe == ProbeResult.AccessEnded)
        {
            return new WatchEnd(LinkFailure.AccessEnded, "the computer no longer knows this phone");
        }

        return returned || ++failures >= LinkRules.ProbeFailures ? new WatchEnd(Final: null, "nothing answered through the link") : null;
    }

    // Who answers on the local port must still be the install this link was made for, before the credential is sent: the name may point elsewhere now.
    private async ValueTask<ProbeResult> Probe(LiveLink live, CancellationToken stop)
    {
        var reached = await ports.Http.Reached(live.LocalPort, stop).ConfigureAwait(false);
        if (reached.Kind == ReachKind.NoAnswer)
        {
            return ProbeResult.Bad;
        }

        if (reached is not { Kind: ReachKind.Sindri, Install: { } id } || id != live.Install)
        {
            _change = new InstallChange(live.Install, reached.Install);
            return ProbeResult.ComputerChanged;
        }

        var answer = await ports.Http.Check(live.LocalPort, live.Credential, stop).ConfigureAwait(false);
        return answer.Kind switch
        {
            CheckKind.Ok => ProbeResult.Good,
            CheckKind.Lost => ProbeResult.AccessEnded,
            CheckKind.NoAnswer => ProbeResult.Bad,
            CheckKind.Other or CheckKind.DataUnreadable => ProbeResult.Bad,
            _ => ProbeResult.Bad,
        };
    }

    private async ValueTask<LiveLink?> Reconnect(string? why, CancellationToken stop)
    {
        while (true)
        {
            _attempt++;
            box.Set(LinkState.Reconnecting(_attempt, why));
            await Task.Delay(LinkRules.Backoff(_attempt), environment.Clock, stop).ConfigureAwait(false);
            var outcome = await Redial(stop).ConfigureAwait(false);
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
}

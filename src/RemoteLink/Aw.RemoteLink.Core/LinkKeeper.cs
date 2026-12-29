namespace Aw.RemoteLink.Core;

/// <summary>
/// Keeps one connected link: probes it every 15 seconds and, when it drops, makes a new one with a growing wait. Before each probe it asks who answers
/// (the install id must still be the one the link was made for), and only then sends the credential. A reconnect signs in with the key, never pairs and
/// never uses a password. Right after a return the first try has no wait. The wait starts over only after the first good probe of a new link, so a link that drops at once doesn't redial every second.
/// </summary>
internal sealed partial class LinkKeeper(Computer computer, LinkPorts ports, LinkEnvironment environment, LinkStateBox box, LinkDialer dialer)
{
    /// <summary>How many tries in a row the key may be refused with the app on the screen before the person is told: 30 seconds of waiting.</summary>
    private const int RefusedTries = 5;

    private const string NothingAnswered = "nothing answered through the link";

    private TaskCompletionSource _kick = NewKick();
    private int _attempt;
    private int _refused;   // tries in a row the key was refused with the app on the screen; a locked phone has it off the screen
    private InstallChange? _change;
    private int _dialRound;   // the box's round that the last decision to dial looked at
    private bool _fresh;      // the reconnect's next try follows such an event, so it doesn't count
    private LinkFailure? _lastTry;   // why the reconnect's last try failed
    private TaskCompletionSource? _asked;   // a person's "try now": ends the pause before the next try; null while a dial runs
    private TaskCompletionSource? _try;     // ends with the try under way, or the next one; null while the link isn't being made again
    private Task _givenUp = Task.CompletedTask;   // ends when every check that was given up has ended

    // For a test: whether a "check now" is asked and the keeper hasn't taken it yet.
    internal bool IsCheckAsked => Volatile.Read(ref _kick).Task.IsCompleted;

    // For a test: ends when every check given up so far has ended, so that its late answer has had whatever effect it has.
    internal Task ChecksGivenUp => Volatile.Read(ref _givenUp);

    /// <summary>Asks for a probe now (the app came back from the background).</summary>
    internal void Wake() => _ = Volatile.Read(ref _kick).TrySetResult();

    /// <summary>Ends the reconnect's pause, so that its next try is made at once. While a dial runs it starts nothing.</summary>
    /// <returns>Ends with that try, or the one under way; ended already when the link isn't being made again.</returns>
    internal Task DialNow()
    {
        if (Volatile.Read(ref _try) is not { } current)
        {
            return Task.CompletedTask;
        }

        _ = Volatile.Read(ref _asked)?.TrySetResult();
        return current.Task;
    }

    // why: the ask's source is there before the try's, so whoever sees a try can also end the pause in front of it
    private void TryBegins()
    {
        _ = Interlocked.CompareExchange(ref _asked, NewKick(), comparand: null);
        _ = Interlocked.CompareExchange(ref _try, NewKick(), comparand: null);
    }

    private void TryEnded(bool another)
    {
        Volatile.Write(ref _asked, another ? NewKick() : null);
        _ = Interlocked.Exchange(ref _try, another ? NewKick() : null)?.TrySetResult();
    }

    /// <summary>What the person reads when the device's store or key gave a refusal.</summary>
    /// <param name="refused">What the platform threw.</param>
    /// <returns>The sentence.</returns>
    internal static string KeyRefused(Exception refused) => $"This device couldn't use its saved key: {refused.Message}.";

    /// <summary>
    /// Readies a keeper that has no link: a dial that no person asked for failed, and the run goes on from there. Call it before that run, so
    /// that a person's "try now" is taken from the start.
    /// </summary>
    /// <param name="round">The <see cref="LinkStateBox.Round"/> the failed dial began in: a return or a changed network since then ends the first wait.</param>
    /// <param name="keyRefused">True when the phone's own key was refused, which counts as one of the <see cref="RefusedTries"/>.</param>
    internal void GoingOn(int round, bool keyRefused)
    {
        (_dialRound, _refused) = (round, keyRefused ? 1 : 0);
        TryBegins();
    }

    /// <summary>Keeps the link until the token is cancelled or something only a person can fix happens.</summary>
    /// <param name="first">The link that works now, or null when there is none yet.</param>
    /// <param name="lost">With no link: what the failed dial met. Otherwise null.</param>
    /// <param name="stop">Ends the keeping; whatever the keeper holds is released.</param>
    /// <returns>A task that ends when the keeper has.</returns>
    internal async Task Run(LiveLink? first, WatchEnd? lost, CancellationToken stop)
    {
        var live = first;
        var ended = false;
        try
        {
            if (lost is not null)
            {
                live = await Reconnect(lost, stop).ConfigureAwait(false);
            }

            while (live is not null)
            {
                var end = await Watch(live, stop).ConfigureAwait(false);
                live.Release();
                if (end.Final is { } final)
                {
                    box.Set(end.Change is { } change ? LinkState.Failed(change) : LinkState.Failed(final, end.Detail));
                    ended = true;
                    return;
                }

                live = end.Next ?? await Reconnect(end, stop).ConfigureAwait(false);
            }

            ended = true;
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            ended = true;
        }
        finally
        {
            TryEnded(another: false);
            live?.Release();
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

            // why: what this look finds is judged as of here. A return or a changed network after it ends the reconnect's next wait.
            var round = _dialRound = box.Round;
            if (woke == Woke.Dropped)
            {
                return new WatchEnd(Final: null, await dropped.ConfigureAwait(false), Returned: box.WantsProof);
            }

            // In doubt means a return or a changed network: the old link may be long dead, so it is raced.
            if (box.WantsProof)
            {
                if (await RaceAsATry(live, dropped, stop).ConfigureAwait(false) is { } raced)
                {
                    return raced;
                }

                failures = 0;
                continue;
            }

            if (await ProbeUnlessMoved(live, round, stop).ConfigureAwait(false) is not { } probe)
            {
                continue;
            }

            if (probe == ProbeResult.Good)
            {
                box.Prove(live.LocalPort, round);
            }

            if (Judge(probe, ref failures) is { } end)
            {
                return end;
            }
        }
    }

    // The race is a try to whoever asks for one. A race that ends in neither a link nor an end goes on as the reconnect's first try, still under way.
    private async ValueTask<WatchEnd?> RaceAsATry(LiveLink live, Task<string> dropped, CancellationToken stop)
    {
        TryBegins();
        var raced = await Race(live, dropped, stop).ConfigureAwait(false);
        if (raced is not { Final: null, Next: null })
        {
            TryEnded(another: false);
        }

        return raced;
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

    // A good probe starts the failure count and the backoff over. A probe that finds nothing ends the link on the second miss in a row (a phone that
    // slept keeps a dead session for a while); right after a return the race decides instead.
    private WatchEnd? Judge(ProbeResult probe, ref int failures)
    {
        if (probe == ProbeResult.Good)
        {
            (failures, _attempt) = (0, 0);
            return null;
        }

        return Final(probe) ?? (++failures >= LinkRules.ProbeFailures ? new WatchEnd(Final: null, NothingAnswered) : null);
    }

    private WatchEnd? Final(ProbeResult probe) => probe switch
    {
        ProbeResult.ComputerChanged => new WatchEnd(LinkFailure.ComputerChanged, "another Sindri answers", _change),
        ProbeResult.AccessEnded => new WatchEnd(LinkFailure.AccessEnded, "the computer no longer knows this phone"),
        ProbeResult.Good or ProbeResult.Bad => null,
        _ => null,
    };

    // Who answers on the local port must still be the install this link was made for, before the credential is sent: the name may point elsewhere now.
    private async ValueTask<ProbeResult> Probe(LiveLink live, CancellationToken stop)
    {
        var reached = await ports.Http.Reached(live.LocalPort, stop).ConfigureAwait(false);

        // why: an answer to a check that was given up notes nothing and gets no credential, also from a call that ignored the cancellation
        stop.ThrowIfCancellationRequested();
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
}

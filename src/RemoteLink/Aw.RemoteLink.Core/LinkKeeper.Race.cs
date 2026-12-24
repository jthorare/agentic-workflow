namespace Aw.RemoteLink.Core;

/// <summary>
/// The race after a return or a changed network. The old link is asked as always. When it has not answered within <see cref="LinkRules.ReturnPatience"/>, a
/// reconnect's dial starts beside it: the same key, host key pin and install id check, and no pairing. The first that answers stays; the other is closed
/// before the keeper goes on, so at most one of them is ever watched.
/// </summary>
internal sealed partial class LinkKeeper
{
    // Null: the old link answered and stays.
    private async ValueTask<WatchEnd?> Race(LiveLink live, Task<string> dropped, CancellationToken stop)
    {
        var round = box.Round;
        using var asking = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var asked = Probe(live, asking.Token).AsTask();
        RaceDial? dial = null;
        try
        {
            dial = await DialWhenLate(asked, dropped, stop).ConfigureAwait(false);
            if (await Winner(asked, dropped, dial, stop).ConfigureAwait(false) is { } won)
            {
                // The old link goes before anyone is told the new port.
                live.Release();
                box.Prove(won.LocalPort, won.Round);
                _attempt = 0;
                dial?.Dispose();
                dial = null;   // its link is the one to watch now; closing the dial would release it
                return new WatchEnd(Final: null, string.Empty, Next: won);
            }

            var probe = asked.IsCompleted ? await asked.ConfigureAwait(false) : ProbeResult.Bad;
            var (end, taken) = OldSaid(probe, live, round, dial);
            dial = taken ? null : dial;
            return end;
        }
        finally
        {
            await asking.CancelAsync().ConfigureAwait(false);
            await ((Task)asked).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (dial is not null)
            {
                await dial.Close().ConfigureAwait(false);
            }
        }
    }

    // What the old link's answer means when the new one is not up. Taken: the dial goes on as the first try of the reconnect.
    private (WatchEnd? End, bool Taken) OldSaid(ProbeResult probe, LiveLink live, int round, RaceDial? dial)
    {
        if (probe == ProbeResult.Good)
        {
            box.Prove(live.LocalPort, round);
            _attempt = 0;
            return (null, false);
        }

        if (Final(probe) is { } end)
        {
            return (end, false);
        }

        // A dial that failed while the old link was still asked is no try: the first one after this has no wait.
        var running = dial is { FailedForNow: false } ? dial : null;
        return (new WatchEnd(Final: null, NothingAnswered, Returned: !box.Suspended, Dial: running), running is not null);
    }

    // A second tunnel only for an old one that is slow to answer, and never with the app off the screen.
    private async ValueTask<RaceDial?> DialWhenLate(Task asked, Task dropped, CancellationToken stop)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var late = Task.Delay(LinkRules.ReturnPatience, environment.Clock, wait.Token);
        var first = await Task.WhenAny(asked, dropped, late).ConfigureAwait(false);
        await wait.CancelAsync().ConfigureAwait(false);
        stop.ThrowIfCancellationRequested();
        return first == late && !box.Suspended ? new RaceDial(token => Redial(token).AsTask(), stop) : null;
    }

    // Waits until the old link has said something or the new one is up. The old one's answer counts first: it may say that this is another computer.
    private static async ValueTask<LiveLink?> Winner(Task asked, Task dropped, RaceDial? dial, CancellationToken stop)
    {
        if (dial is not null)
        {
            _ = await Task.WhenAny(asked, dropped, dial.Outcome).ConfigureAwait(false);
            if (!asked.IsCompleted && dial.Live is { } live)
            {
                stop.ThrowIfCancellationRequested();
                return live;
            }
        }

        _ = await Task.WhenAny(asked, dropped).ConfigureAwait(false);
        stop.ThrowIfCancellationRequested();
        return null;
    }
}

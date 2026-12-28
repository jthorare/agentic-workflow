using Aw.Sindri.Core.PhonePush;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Core.WaitingNotices;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.PhonePush;

/// <summary>
/// Tells the phones that something waits, and holds the sends that are open. <see cref="Tell"/> starts them and returns, because one send can take 10
/// minutes. A phone has one send at a time: a newer one cancels the older and waits for it, so an old count can't arrive last.
/// </summary>
/// <param name="store">The paired devices and their addresses.</param>
/// <param name="push">Sends to one phone.</param>
/// <param name="clock">Says which devices are live.</param>
/// <param name="connections">Says that an off is under way, or ended without a record of it.</param>
/// <param name="log">Says why a send broke.</param>
internal sealed partial class PhoneSends(IPairedDeviceStore store, IPhonePush push, TimeProvider clock, RemoteConnections connections, ILogger<PhoneSends> log)
    : IWaitingTeller, IPhoneSends, IDisposable
{
    private readonly SemaphoreSlim _turn = new(1, 1);

    // the newest send to each address, by Apple's token
    private readonly Dictionary<string, (CancellationTokenSource Stop, Task Done)> _sends = new(StringComparer.Ordinal);

    private int _told;   // the count the phones got last

    /// <summary>Starts a send of the count of all that waits to each live phone, unless remote access is off.</summary>
    /// <param name="batch">What waits.</param>
    /// <param name="cancellationToken">Cancels the reads, not a send that started.</param>
    /// <returns>Done, without waiting for Apple.</returns>
    public async ValueTask Tell(WaitingBatch batch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(batch);
        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var on = await On(cancellationToken).ConfigureAwait(false);
            if (await Live(cancellationToken).ConfigureAwait(false) is not { } live)
            {
                return;
            }

            push.Keep(live);   // why: a phone past its 30 days is in no revoke, and doctor must stop warning about it
            if (!on || live.Count == 0)
            {
                return;
            }

            // why the install id: it is random, names no computer, and the phone can already read it from '/app/ready'
            var install = await store.InstallKey(cancellationToken).ConfigureAwait(false);
            if (install.IsError)
            {
                return;
            }

            // why: a total that misses the asking agents may be too small, and it replaces the count on the phone
            _told = batch.Partial ? Math.Max(batch.Total, _told) : batch.Total;
            var note = new PushNote(_told, install.Value);
            foreach (var address in live)
            {
                Start(address, note);
            }
        }
        finally
        {
            _ = _turn.Release();
        }
    }

    /// <inheritdoc/>
    public async ValueTask Still(int waiting, CancellationToken cancellationToken)
    {
        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _told = Math.Min(_told, waiting);   // why: what was answered must not come back with a later partial total
        }
        finally
        {
            _ = _turn.Release();
        }
    }

    /// <inheritdoc/>
    public async ValueTask Refresh(CancellationToken cancellationToken)
    {
        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var on = await On(cancellationToken).ConfigureAwait(false);
            var live = await Live(cancellationToken).ConfigureAwait(false);
            var wanted = on && live is not null ? live.Select(static a => a.DeviceToken) : [];
            await End([.. _sends.Keys.Except(wanted, StringComparer.Ordinal)]).ConfigureAwait(false);
            if (live is not null)
            {
                push.Keep(live);
            }
        }
        finally
        {
            _ = _turn.Release();
        }
    }

    /// <inheritdoc/>
    public async Task StopAll(CancellationToken cancellationToken)
    {
        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await End([.. _sends.Keys]).ConfigureAwait(false);
        }
        finally
        {
            _ = _turn.Release();
        }
    }

    /// <summary>Waits for every send that started; a test's way to see what came of them.</summary>
    /// <returns>Done when none is open.</returns>
    internal Task Settled() => Task.WhenAll(_sends.Values.Select(static s => s.Done));

    public void Dispose()
    {
        foreach (var (stop, _) in _sends.Values)
        {
            stop.Cancel();
        }

        _sends.Clear();   // why: the container disposes it once for each registration
        _turn.Dispose();
    }

    private void Start(PushAddress address, PushNote note)
    {
        (CancellationTokenSource Stop, Task Done)? older = _sends.TryGetValue(address.DeviceToken, out var found) ? found : null;
#pragma warning disable CA2000 // the next send to this address, End or Dispose ends it
        var stop = new CancellationTokenSource();
#pragma warning restore CA2000
        _sends[address.DeviceToken] = (stop, Send(older, address, note, stop.Token));
    }

    private async Task Send((CancellationTokenSource Stop, Task Done)? older, PushAddress address, PushNote note, CancellationToken stop)
    {
        if (older is { } before)
        {
            await Ended(before).ConfigureAwait(false);
        }

        try
        {
            stop.ThrowIfCancellationRequested();
            var outcome = await push.Send(address, note, stop).ConfigureAwait(false);
            if (outcome.Result == PushResult.Gone)
            {
                _ = await store.ForgetGonePushAddress(address.DeviceToken, outcome.GoneSince, CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // a newer count, a revoke or an off took its place
        }
        catch (Exception e) when (e is not OperationCanceledException || !stop.IsCancellationRequested)   // boundary: nobody awaits a send for its result
        {
            LogFailed(log, e.GetType().Name);   // why no message: it may name the request's path, which holds the address
        }
    }

    private async ValueTask End(IReadOnlyList<string> tokens)
    {
        foreach (var token in tokens)
        {
            await Ended(_sends[token]).ConfigureAwait(false);
            _ = _sends.Remove(token);
        }
    }

    private static async ValueTask Ended((CancellationTokenSource Stop, Task Done) send)
    {
        await send.Stop.CancelAsync().ConfigureAwait(false);
        await send.Done.ConfigureAwait(false);
        send.Stop.Dispose();
    }

    private async ValueTask<bool> On(CancellationToken cancellationToken)
    {
        var state = await store.State(cancellationToken).ConfigureAwait(false);
        return !connections.Off && state.IsSuccess && state.Value.Enabled;
    }

    // each address once, of devices that may connect now; null when the store can't be read
    private async ValueTask<IReadOnlyList<PushAddress>?> Live(CancellationToken cancellationToken)
    {
        var targets = await store.PushTargets(cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        return targets.IsError
            ? null
            : [.. targets.Value.Where(t => t.Device.LiveAt(now)).Select(static t => t.Address).DistinctBy(static a => a.DeviceToken, StringComparer.Ordinal)];
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A notification to a phone broke with {Kind}")]
    private static partial void LogFailed(ILogger logger, string kind);
}

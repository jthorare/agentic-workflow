using Aw.Sindri.Core.PhonePush;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.WaitingNotices;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.PhonePush;

/// <summary>
/// Tells the phones that something waits, and holds the sends that are open. <see cref="Tell"/> starts them and returns, because one send can take 10
/// minutes. Each phone and category has one send at a time: a newer one cancels the older and waits for it, so an old count can't arrive last.
/// </summary>
/// <param name="store">The paired devices and their addresses.</param>
/// <param name="push">Sends to one phone.</param>
/// <param name="clock">Says which devices are live.</param>
/// <param name="connections">Says that an off is under way, or ended without a record of it.</param>
/// <param name="scrubber">Removes credentials before any text reaches the transport.</param>
/// <param name="log">Says why a send broke.</param>
internal sealed partial class PhoneSends(IPairedDeviceStore store, IPhonePush push, TimeProvider clock,
    RemoteConnections connections, ITextScrubber scrubber, ILogger<PhoneSends> log)
    : IWaitingTeller, IPhoneSends, IDisposable
{
    private readonly SemaphoreSlim _turn = new(1, 1);

    // the newest send to each address, by Apple's token
    private readonly Dictionary<(string Token, PushCategory Category), (CancellationTokenSource Stop, Task Done)> _sends = [];
    private readonly Dictionary<string, long> _lastRefresh = new(StringComparer.Ordinal);
    private int _observed;
    private readonly HashSet<string> _pending = new(StringComparer.Ordinal);

    private int _told;   // the count the phones got last

    /// <summary>Starts a send of the count of all that waits to each live phone, unless remote access is off.</summary>
    /// <param name="batch">What waits.</param>
    /// <param name="cancellationToken">Cancels the reads, not a send that started.</param>
    /// <returns>Done, without waiting for Apple.</returns>
    public async ValueTask Tell(WaitingBatch batch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(batch);
        var category = batch is { HighRisk: false, Target: not null } ? PushCategory.NeedsYou : PushCategory.NeedsYouHighRisk;
        await Dispatch(category, tap =>
        {
            // Partial reads can miss agents. Only a complete count can lower the last total.
            _told = batch.Partial ? Math.Max(batch.Total, _told) : batch.Total;
            return new PushNote(_told, tap, category, Clean(batch.CardTitle ?? batch.Title), Clean(batch.Summary), batch.Target);
        }, cancellationToken).ConfigureAwait(false);
    }

    public ValueTask TellPrReady(string repo, int number, string title, string summary, CancellationToken cancellationToken) =>
        Dispatch(PushCategory.PrReady, tap =>
            new PushNote(0, tap, PushCategory.PrReady, Clean(title), Clean(summary), Repo: repo, PullNumber: number), cancellationToken);

    public ValueTask TellMateWaiting(string target, string title, string summary, CancellationToken cancellationToken) =>
        Dispatch(PushCategory.MateUpdate, tap => new PushNote(0, tap, PushCategory.MateUpdate, Clean(title), Clean(summary), target), cancellationToken);

    public ValueTask TellWidgetRefresh(CancellationToken cancellationToken) =>
        Dispatch(PushCategory.WidgetRefresh, static tap => new PushNote(0, tap, PushCategory.WidgetRefresh), cancellationToken);

    // The general scrubber has a minimum token length. Even a short bearer or an SSH public key must stay off APNs.
    [System.Text.RegularExpressions.GeneratedRegex(@"(?i)\b(?:bearer|ssh-(?:rsa|ed25519)|ecdsa-sha2-\S+)\s+[A-Za-z0-9._~+/=-]+",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant, 100)]
    private static partial System.Text.RegularExpressions.Regex Credential { get; }

    private string? Clean(string? text)
    {
        if (text is null)
        {
            return null;
        }

        try
        {
            return Credential.Replace(scrubber.Scrub(text), "[REDACTED]");
        }
        catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            return "[REDACTED]";
        }
    }

    private async ValueTask Dispatch(PushCategory category, Func<string, PushNote> create, CancellationToken cancellationToken, int? waiting = null)
    {
        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var pendingOnly = waiting == _observed;
            if (waiting is { } count)
            {
                _told = Math.Min(_told, count);
                if (pendingOnly && !_pending.Any(token => clock.GetElapsedTime(_lastRefresh[token]) >= TimeSpan.FromMinutes(1)))
                {
                    return;
                }
            }

            if (await SendToLive(category, create, pendingOnly, cancellationToken).ConfigureAwait(false) && waiting.HasValue)
            {
                _observed = waiting.Value;
            }
        }
        finally
        {
            _ = _turn.Release();
        }
    }

    private async ValueTask<bool> SendToLive(PushCategory category, Func<string, PushNote> create, bool pendingOnly, CancellationToken cancellationToken)
    {
        if (!await On(cancellationToken).ConfigureAwait(false) || await Live(cancellationToken).ConfigureAwait(false) is not { } live)
        {
            return false;
        }

        push.Keep([.. live.Select(static t => t.Address)]);
        _pending.IntersectWith(live.Select(static t => t.Address.DeviceToken));
        if (live.Count == 0)
        {
            return true;
        }

        var install = await store.InstallKey(cancellationToken).ConfigureAwait(false);
        if (install.IsError)
        {
            return false;
        }

        var note = create(install.Value);
        foreach (var (device, address) in live)
        {
            if (address.Categories.Allows(category) && (!pendingOnly || _pending.Contains(address.DeviceToken)))
            {
                Start(address, note, device.ExpiresAt);
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public ValueTask Still(int waiting, CancellationToken cancellationToken) =>
        Dispatch(PushCategory.WidgetRefresh, static tap => new PushNote(0, tap, PushCategory.WidgetRefresh), cancellationToken, waiting);

    /// <inheritdoc/>
    public async ValueTask Refresh(CancellationToken cancellationToken)
    {
        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var on = await On(cancellationToken).ConfigureAwait(false);
            var live = await Live(cancellationToken).ConfigureAwait(false);
            var wanted = on && live is not null ? live.ToDictionary(static t => t.Address.DeviceToken, static t => t.Address, StringComparer.Ordinal) : [];
            await End([.. _sends.Keys.Where(k =>
                !wanted.TryGetValue(k.Token, out var address) || !address.Categories.Allows(k.Category))]).ConfigureAwait(false);
            foreach (var token in _lastRefresh.Keys.Except(wanted.Keys, StringComparer.Ordinal).ToArray())
            {
                _ = _lastRefresh.Remove(token);
                _ = _pending.Remove(token);
            }
            if (live is not null)
            {
                push.Keep([.. live.Select(static t => t.Address)]);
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
            _lastRefresh.Clear();
            _pending.Clear();
            push.Keep([]);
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

    private void Start(PushAddress address, PushNote note, DateTimeOffset expires)
    {
        var left = expires - clock.GetUtcNow();
        if (left <= TimeSpan.Zero)
        {
            return;
        }

        var key = (address.DeviceToken, note.Category);
        if (note.Category == PushCategory.WidgetRefresh)
        {
            var now = clock.GetTimestamp();
            if (_lastRefresh.TryGetValue(address.DeviceToken, out var last) && clock.GetElapsedTime(last, now) < TimeSpan.FromMinutes(1))
            {
                _ = _pending.Add(address.DeviceToken);
                return;
            }

            _ = _pending.Remove(address.DeviceToken);
            _lastRefresh[address.DeviceToken] = now;
        }

        (CancellationTokenSource Stop, Task Done)? older = _sends.TryGetValue(key, out var found) ? found : null;
#pragma warning disable CA2000 // the next send to this address, End or Dispose ends it
        var stop = left <= TimeSpan.FromMinutes(11) ? new CancellationTokenSource(left, clock) : new CancellationTokenSource();
#pragma warning restore CA2000
        _sends[key] = (stop, Send(older, address, note, stop.Token));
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

    private async ValueTask End(IReadOnlyList<(string Token, PushCategory Category)> tokens)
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
    private async ValueTask<IReadOnlyList<(PairedDevice Device, PushAddress Address)>?> Live(CancellationToken cancellationToken)
    {
        var targets = await store.PushTargets(cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        return targets.IsError
            ? null
            : [.. targets.Value.Where(t => t.Device.LiveAt(now)).DistinctBy(static t => t.Address.DeviceToken, StringComparer.Ordinal)];
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A notification to a phone broke with {Kind}")]
    private static partial void LogFailed(ILogger logger, string kind);
}

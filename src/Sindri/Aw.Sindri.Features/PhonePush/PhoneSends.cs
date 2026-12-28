using Aw.Sindri.Core.PhonePush;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Features.PhonePush;

/// <summary>What Sindri holds about the sends to the phones. Call <see cref="Refresh"/> after a device or its address changed.</summary>
/// <param name="store">The paired devices and their addresses.</param>
/// <param name="push">Sends to one phone.</param>
/// <param name="clock">Says which devices are live.</param>
internal sealed class PhoneSends(IPairedDeviceStore store, IPhonePush push, TimeProvider clock)
{
    /// <summary>Drops what is kept about an address that no live device has any more.</summary>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>Done. A store that can't be read changes nothing.</returns>
    public async ValueTask Refresh(CancellationToken cancellationToken)
    {
        if (await Live(cancellationToken).ConfigureAwait(false) is { } live)
        {
            push.Keep(live);
        }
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
}

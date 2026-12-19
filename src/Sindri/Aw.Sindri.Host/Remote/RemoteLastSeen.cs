using System.Collections.Concurrent;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Host.Remote;

/// <summary>When each device's 'last seen' was last written, so a busy device writes it once a minute and not once a request.</summary>
/// <param name="clock">The clock.</param>
internal sealed class RemoteLastSeen(TimeProvider clock)
{
    private readonly ConcurrentDictionary<DeviceId, DateTimeOffset> _written = new();

    /// <summary>Whether <paramref name="device"/>'s 'last seen' is due, and if so marks it written now.</summary>
    internal bool Due(DeviceId device, TimeSpan every)
    {
        var now = clock.GetUtcNow();
        var due = !_written.TryGetValue(device, out var at) || now - at >= every;
        if (due)
        {
            _written[device] = now;
        }

        return due;
    }
}

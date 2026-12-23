using Aw.Kernel;

namespace Aw.Sindri.Core.Remote;

/// <summary>The owner's devices as the ledger holds them, read on each call: a revoke counts from the moment it is written.</summary>
/// <param name="store">The paired devices.</param>
/// <param name="clock">The time of the read.</param>
internal sealed class PairedOwnerDevices(IPairedDeviceStore store, TimeProvider clock) : IOwnerDevices
{
    /// <inheritdoc/>
    public async ValueTask<Result<string?>> LiveName(DeviceId device, CancellationToken cancellationToken)
    {
        var devices = await store.Devices(cancellationToken).ConfigureAwait(false);
        return devices.IsError ? devices.Error : devices.Value.FirstOrDefault(d => d.Id == device && d.LiveAt(clock.GetUtcNow()))?.Name;
    }
}

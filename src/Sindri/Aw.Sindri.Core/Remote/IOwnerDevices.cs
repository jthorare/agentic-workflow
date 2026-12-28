using Aw.Kernel;

namespace Aw.Sindri.Core.Remote;

/// <summary>Looks one paired device up, for the check that runs right before a command the device approved. It only reads.</summary>
public interface IOwnerDevices
{
    /// <summary>The name of a device that may connect now.</summary>
    /// <param name="device">The device.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Its name, or null when it is unknown, revoked or unused for too long.</returns>
    public ValueTask<Result<string?>> LiveName(DeviceId device, CancellationToken cancellationToken);
}

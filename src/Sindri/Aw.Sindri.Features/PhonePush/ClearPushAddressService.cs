using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Features.PhonePush;

/// <summary>Forgets the calling device's Apple address. Forgetting one that was never stored is fine.</summary>
/// <param name="store">The paired devices.</param>
/// <param name="callers">Names the calling device.</param>
/// <param name="sends">Drops what is kept about the address that is no longer the device's.</param>
internal sealed class ClearPushAddressService(IPairedDeviceStore store, ICallerContextAccessor callers, PhoneSends sends)
    : IService<ClearPushAddressRequest, PushAddressResponse>
{
    public async ValueTask<Result<PushAddressResponse>> Handle(ClearPushAddressRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var device = PushCaller.Device(callers);
        if (device.IsError)
        {
            return device.Error;
        }

        var written = await store.ForgetPushAddress(device.Value, cancellationToken).ConfigureAwait(false);
        await sends.Refresh(CancellationToken.None).ConfigureAwait(false);
        return PushCaller.Stored(written, notifications: false);
    }
}

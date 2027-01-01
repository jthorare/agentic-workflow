using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.PhonePush;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Features.PhonePush;

/// <summary>Stores the calling device's Apple address. A refusal never repeats the address, and nothing here logs it.</summary>
/// <param name="store">The paired devices.</param>
/// <param name="callers">Names the calling device.</param>
/// <param name="sends">Drops what is kept about the address that is no longer the device's.</param>
/// <param name="push">Says whether this computer can send.</param>
internal sealed class SetPushAddressService(IPairedDeviceStore store, ICallerContextAccessor callers, PhoneSends sends, IPhonePush push)
    : IService<SetPushAddressRequest, PushAddressResponse>
{
    // why a range: Apple says a device token's length may change
    private const int Shortest = 32;
    private const int Longest = 512;

    public async ValueTask<Result<PushAddressResponse>> Handle(SetPushAddressRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var device = PushCaller.Device(callers);
        if (device.IsError)
        {
            return device.Error;
        }

        if (request.Token is not { Length: >= Shortest and <= Longest } token || !token.All(char.IsAsciiHexDigit))
        {
            return SindriErrors.InvalidInput.With("'token' is Apple's device token: 32 to 512 hex digits");
        }

        if (request.Environment is not { } environment
            || (!string.Equals(environment, "sandbox", StringComparison.Ordinal) && !string.Equals(environment, "production", StringComparison.Ordinal)))
        {
            return SindriErrors.InvalidInput.With("'environment' is 'sandbox' or 'production'");
        }

        var written = await store.SetPushAddress(device.Value, token.ToLowerInvariant(), environment, request.Categories,
            cancellationToken).ConfigureAwait(false);
        await sends.Refresh(CancellationToken.None).ConfigureAwait(false);
        var stored = PushCaller.Stored(written, notifications: true);
        return stored.IsError ? stored : stored.Value with { CanSend = push.CanSend() };
    }
}

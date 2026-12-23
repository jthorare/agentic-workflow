using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>
/// Pairs a device: a fresh 256-bit credential whose hash is stored in the same transaction that consumes the code. A text that can't be a code is refused without
/// touching the store, and a wrong code of the right shape changes nothing either: a right code always pairs.
/// </summary>
/// <param name="store">The codes and devices.</param>
/// <param name="entropy">The randomness port.</param>
/// <param name="notice">Tells the owner.</param>
internal sealed class PairDeviceService(IPairedDeviceStore store, IRemoteEntropy entropy, PairedNotice notice) : IService<PairDeviceRequest, PairDeviceResponse>
{
    private const int MaxName = 64;

    public async ValueTask<Result<PairDeviceResponse>> Handle(PairDeviceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (RemoteSecrets.NormalizeCode(request.Code) is not { } code)
        {
            return SindriErrors.RemotePairRefused.With("That isn't a pair code: it is 26 letters and digits (fix: type the code 'sindri remote pair' printed)");
        }

        var fresh = RemoteSecrets.NewToken(entropy);
        var attempt = await store.Pair(RemoteSecrets.Hash(code), RemoteSecrets.Hash(fresh), Name(request.Name), cancellationToken).ConfigureAwait(false);
        if (attempt.IsError)
        {
            return attempt.Error;
        }

        if (attempt.Value.Device is not { } device)
        {
            return SindriErrors.RemotePairRefused.With("That pair code doesn't pair: it is wrong, expired, used or replaced by a newer one (fix: on the host run 'sindri remote pair' for a new one)");
        }

        await notice.Send(device).ConfigureAwait(false);
        return new PairDeviceResponse(device.Id, device.Name, fresh);
    }

    // why: the name is shown to the owner in a terminal and the app, so it carries no control characters and has a length
    private static string Name(string? given)
    {
        var clean = new string([.. (given ?? string.Empty).Where(static c => !char.IsControl(c))]).Trim();
        return clean.Length == 0 ? "device" : clean.Length > MaxName ? clean[..MaxName] : clean;
    }
}

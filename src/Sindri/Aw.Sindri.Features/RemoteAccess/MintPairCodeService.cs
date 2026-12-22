using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>Mints a 128-bit pair code and stores its hash. Only the owner at the keyboard: a paired device can't pair another one, and neither can an agent session.</summary>
/// <param name="store">Where the code's hash goes.</param>
/// <param name="entropy">The randomness port.</param>
/// <param name="listener">The remote port, for the tunnel lines.</param>
/// <param name="callers">The current caller.</param>
internal sealed class MintPairCodeService(IPairedDeviceStore store, IRemoteEntropy entropy, IRemoteListener listener, ICallerContextAccessor callers) : IService<MintPairCodeRequest, MintPairCodeResponse>
{
    public async ValueTask<Result<MintPairCodeResponse>> Handle(MintPairCodeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessKeyboard(callers, "Minting a pair code") is { } refused)
        {
            return refused;
        }

        var state = await store.State(cancellationToken).ConfigureAwait(false);
        if (state.IsError)
        {
            return state.Error;
        }

        if (!state.Value.Enabled)
        {
            return SindriErrors.RemoteOff.With("Remote access is off, so a code couldn't be used (fix: sindri remote on)");
        }

        var code = RemoteSecrets.NewCode(entropy);
        var minted = await store.Mint(RemoteSecrets.Hash(RemoteSecrets.NormalizeCode(code) ?? code), RemoteSecrets.CodeLife, cancellationToken).ConfigureAwait(false);
        return minted.IsError
            ? minted.Error
            : new MintPairCodeResponse(code, minted.Value.ExpiresAt, RemoteTunnel.Command(listener.Port, listener.SshTarget), RemoteTunnel.Url(listener.Port));
    }
}

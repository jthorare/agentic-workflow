using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>Mints a 128-bit pair code and stores its hash. A person may, and an agent session that holds this start's token, so not a sandboxed one (the owner's decision, 2026-12-22: an agent may pair a phone); a paired device can't pair another one.</summary>
/// <param name="store">Where the code's hash goes.</param>
/// <param name="entropy">The randomness port.</param>
/// <param name="listener">The remote port, for the tunnel lines.</param>
/// <param name="callers">The current caller.</param>
internal sealed class MintPairCodeService(IPairedDeviceStore store, IRemoteEntropy entropy, IRemoteListener listener, ICallerContextAccessor callers) : IService<MintPairCodeRequest, MintPairCodeResponse>
{
    public async ValueTask<Result<MintPairCodeResponse>> Handle(MintPairCodeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.Refusal(callers, "Minting a pair code") is { } refused)
        {
            return refused;
        }

        if (!UnsandboxedCaller.Proven(callers) || callers.Current is not { } caller)
        {
            return SindriErrors.AuthRefused.With(
                "Sindri can't tell that this caller runs outside a sandbox, so it makes no pair code: a sandboxed session could pair itself and get out (fix: run 'sindri remote pair' in your own terminal, or in an agent session that isn't sandboxed)");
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

        if (Closed() is { } closed)
        {
            return closed;
        }

        var code = RemoteSecrets.NewCode(entropy);
        var minted = await store.Mint(RemoteSecrets.Hash(RemoteSecrets.NormalizeCode(code) ?? code), RemoteSecrets.CodeLife, caller.Actor, cancellationToken).ConfigureAwait(false);
        return minted.IsError
            ? minted.Error
            : new MintPairCodeResponse(code, minted.Value.ExpiresAt, RemoteTunnel.Command(listener.Port, listener.SshTarget), RemoteTunnel.Url(listener.Port));
    }

    // why: the tunnel lines name the port; while it is closed, whatever holds it would get the code
    private Error? Closed()
    {
        var opening = listener.Opening;   // read first: an open that ends in between leaves its reason behind
        if (listener.Listening)
        {
            return null;
        }

        if (listener.ClosedReason is { } why)
        {
            return SindriErrors.RemoteOff.With(why);
        }

        return opening
            ? SindriErrors.RemoteOpening.With("the remote port is still opening, so no pair code is made yet (fix: run this again)")
            : SindriErrors.RemoteOff.With("the remote port is closed, so no pair code is made (fix: run 'sindri doctor' on this computer)");
    }
}

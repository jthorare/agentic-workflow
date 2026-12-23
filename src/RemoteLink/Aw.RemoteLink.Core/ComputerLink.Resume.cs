using System.Security.Cryptography;
using Aw.Kernel;

namespace Aw.RemoteLink.Core;

/// <summary>The dial after a return, which no person asked for.</summary>
public sealed partial class ComputerLink
{
    // Resume's dial: the reconnect's rules (no pairing, no password) on a link that is idle or lost. No credential stored: nothing to dial with, so it stays as it is.
    private async ValueTask<Result<LinkState>> ResumeDial(int closes, CancellationToken cancellationToken)
    {
        if (ClosedSince(closes) || _box.Current is not ({ Phase: LinkPhase.Idle } or { Phase: LinkPhase.Failed, Failure: LinkFailure.ConnectionLost }))
        {
            return _box.Current;
        }

        try
        {
            return await DialAgain(cancellationToken).ConfigureAwait(false);
        }
        catch (CryptographicException refused)
        {
            // why: the phone can lock again before this has read the key. A lost link is dialled again at the next return, a failed one waits for a tap
            return Rest(LinkFailure.ConnectionLost, LinkKeeper.KeyRefused(refused));
        }
    }

    private async ValueTask<Result<LinkState>> DialAgain(CancellationToken cancellationToken)
    {
        var stored = await _ports.Secrets.Load(Computer.Id, cancellationToken).ConfigureAwait(false);
        if (stored is { Credential: null, IsUnreadable: false })
        {
            return _box.Current;
        }

        var signer = await _ports.Keys.KeyFor(Computer.Id, cancellationToken).ConfigureAwait(false);
        return Finish(await _dialer.Dial(new DialPlan(SshSignIn.WithKey(signer), MayPair: false), stored, cancellationToken).ConfigureAwait(false));
    }
}

using Aw.Kernel;

namespace Aw.RemoteLink.Core;

/// <summary>The two answers a person gives when the saved identity can't be used as it is.</summary>
public sealed partial class ComputerLink
{
    private async ValueTask<Result<LinkState>> AcceptChange(CancellationToken cancellationToken)
    {
        if (_box.Current is not { Phase: LinkPhase.Failed, Failure: LinkFailure.ComputerChanged })
        {
            return RemoteLinkErrors.NotNow.With("no change of computer waits for an answer");
        }

        _wasUp = false;
        var stored = await _ports.Secrets.Load(Computer.Id, cancellationToken).ConfigureAwait(false);
        await _ports.Secrets.Save(Computer.Id, stored with { Credential = null, Paired = null }, cancellationToken).ConfigureAwait(false);
        return await Begin(PendingCall.Connect, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<LinkState>> Forget(CancellationToken cancellationToken)
    {
        if (_box.Current is not { Phase: LinkPhase.Failed, Failure: LinkFailure.SavedIdentityUnreadable })
        {
            return RemoteLinkErrors.NotNow.With("what is saved about this computer reads fine");
        }

        _wasUp = false;
        await _ports.Secrets.Save(Computer.Id, StoredLink.Empty, cancellationToken).ConfigureAwait(false);
        return await Begin(PendingCall.Connect, cancellationToken).ConfigureAwait(false);
    }
}

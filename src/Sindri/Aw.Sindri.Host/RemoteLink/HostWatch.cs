using Aw.Kernel;
using Aw.RemoteLink.Core;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Host.RemoteLink;

/// <summary>Connects one link and waits until the person stops it or must do something.</summary>
internal sealed class HostWatch(ComputerLink link, HostRecord record, HostReporter reporter, TimeProvider clock)
{
    private readonly SshHost _host = record.Host;

    /// <summary>Runs the link.</summary>
    /// <param name="pair">Whether this connect may pair.</param>
    /// <param name="cancellationToken">The person's stop.</param>
    /// <returns>What the person must fix, or null after their stop.</returns>
    internal async ValueTask<Error?> UntilStopped(bool pair, CancellationToken cancellationToken)
    {
        var token = record.Store.Token(_host);
        if (token.IsError)
        {
            return token.Error;
        }

        if (!pair && token.Value is null)
        {
            return LinkWords.Unpaired(_host);
        }

        var why = await Connect(pair, cancellationToken).ConfigureAwait(false);
        if (why is not null || cancellationToken.IsCancellationRequested)
        {
            return cancellationToken.IsCancellationRequested ? null : why;
        }

        var failed = reporter.Failed;
        var stop = Task.Delay(Timeout.InfiniteTimeSpan, clock, cancellationToken);
        return await Task.WhenAny(failed, stop).ConfigureAwait(false) == stop ? null : LinkWords.Of(_host, await failed.ConfigureAwait(false));
    }

    private async ValueTask<Error?> Connect(bool pair, CancellationToken cancellationToken)
    {
        var dialed = pair ? await link.Connect(cancellationToken).ConfigureAwait(false) : await link.ConnectWithoutPairing(cancellationToken).ConfigureAwait(false);
        if (dialed is { IsSuccess: true, Value: { Phase: LinkPhase.CheckingHostKey, HostKey: { } seen } })
        {
            // ssh checked this key against known_hosts before it signed in, so a first key needs no second question. Another key than last time does.
            if (seen.IsChanged)
            {
                return LinkWords.KeyChanged(_host);
            }

            dialed = await link.TrustHostKey(cancellationToken).ConfigureAwait(false);
        }

        // The person's own connect may replace a pairing that the host ended. The install is still the one it paired with, or the link would say so.
        if (pair && dialed is { IsSuccess: true, Value.Failure: LinkFailure.AccessEnded })
        {
            dialed = await link.PairAgain(cancellationToken).ConfigureAwait(false);
        }

        return dialed.IsError ? dialed.Error : dialed.Value.Phase == LinkPhase.Failed ? LinkWords.Of(_host, dialed.Value) : null;
    }
}

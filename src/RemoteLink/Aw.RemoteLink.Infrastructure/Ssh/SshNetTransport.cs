using Aw.RemoteLink.Core;
using Renci.SshNet;

namespace Aw.RemoteLink.Infrastructure.Ssh;

/// <summary>The in-process ssh client: SSH.NET behind <see cref="ISshTransport"/>.</summary>
internal sealed class SshNetTransport(TimeProvider clock) : ISshTransport
{
    public async ValueTask<SshOpenResult> Open(SshEndpoint endpoint, SshSignIn signIn, Func<HostKeyOffer, bool> trust, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(signIn);
        ArgumentNullException.ThrowIfNull(trust);
        cancellationToken.ThrowIfCancellationRequested();

        var gate = new HostKeyGate(trust);
#pragma warning disable CA2000 // why: the session owns the client and the methods; the caller gets it, or Abandon closes it
        var methods = new SignInMethods(endpoint.User, signIn);
        var client = new SshClient(new ConnectionInfo(endpoint.Host, endpoint.Port, endpoint.User, methods.All) { Timeout = SshNetLimits.ConnectStep });
        client.HostKeyReceived += gate.Answer;
        var session = new SshNetSession(client, methods, clock);
#pragma warning restore CA2000
        try
        {
            // SSH.NET signs in with blocking waits even in ConnectAsync, so the connect runs on the pool and a cancelled caller leaves at once.
            await Task.Run(() => client.ConnectAsync(cancellationToken), cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);
            session.Watch();
            return SshOpenResult.Opened(session);
        }
        catch (Exception thrown)
        {
            var failure = OpenFailures.From(thrown, gate, methods);
            session.Abandon();
            cancellationToken.ThrowIfCancellationRequested();
            return SshOpenResult.Refused(failure);
        }
    }
}

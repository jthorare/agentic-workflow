namespace Aw.RemoteLink.Core;

/// <summary>
/// The ssh client the link runs on: in process, because iOS has no ssh program. The adapter (SSH.NET) fills this port.
/// <para>
/// Contract (<c>SshTransportContract</c>): a failure is one of <see cref="SshOpenFailureKind"/>, never an exception; <see cref="Open"/> calls the
/// trust callback on the thread of the library's host-key event and waits for no person (the answer is a plain bool); a refused key ends the open
/// with <see cref="SshOpenFailureKind.HostKeyRejected"/> and the key that was shown. Disposing a session or a forward never blocks the caller beyond
/// a short limit, even when the link is dead: the library's own disconnect hangs on a dropped link, so the adapter disposes on the side.
/// </para>
/// </summary>
public interface ISshTransport
{
    /// <summary>Opens a connection and signs in.</summary>
    /// <param name="endpoint">Where to connect.</param>
    /// <param name="signIn">How to sign in.</param>
    /// <param name="trust">Called once with the host key the computer shows. True goes on; false ends the open with a host key refusal.</param>
    /// <param name="cancellationToken">Ends the open; nothing stays open.</param>
    /// <returns>The session, or the failure.</returns>
    public ValueTask<SshOpenResult> Open(SshEndpoint endpoint, SshSignIn signIn, Func<HostKeyOffer, bool> trust, CancellationToken cancellationToken);
}

namespace Aw.RemoteLink.Core;

/// <summary>
/// The ssh client the link runs on. A phone uses one in process (SSH.NET), because iOS has no ssh program. A computer uses the person's own ssh program.
/// <para>
/// Contract ('SshTransportContract'): a failure is one of <see cref="SshOpenFailureKind"/>, never an exception; <see cref="Open"/> calls the
/// trust callback on the thread of the library's host-key event and waits for no person (the answer is a plain bool); a refused key ends the open
/// with <see cref="SshOpenFailureKind.HostKeyRejected"/> and the key that was shown. Disposing a session or a forward never blocks the caller beyond
/// a short limit, even when the link is dead: the library's own disconnect hangs on a dropped link, so the adapter disposes on the side.
/// </para>
/// <para>
/// Today the carrier is a TCP port forward: <see cref="ISshSession.Forward"/> gives a local port. A stdio carrier (a channel the app reads and writes
/// directly) may replace it later, so nothing else in Core assumes the forward is the only way to reach the computer's Sindri.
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

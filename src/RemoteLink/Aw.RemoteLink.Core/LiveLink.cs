namespace Aw.RemoteLink.Core;

/// <summary>A working link: the session, the forward on it and what was proven on the way.</summary>
internal sealed class LiveLink(ISshSession session, ISshForward forward, InstallId install, DeviceCredential credential, int round)
{
    private int _released;

    /// <summary>Gets the session.</summary>
    internal ISshSession Session { get; } = session;

    /// <summary>Gets the forward.</summary>
    internal ISshForward Forward { get; } = forward;

    /// <summary>Gets the install id the forward reached.</summary>
    internal InstallId Install { get; } = install;

    /// <summary>Gets the credential this link uses.</summary>
    internal DeviceCredential Credential { get; } = credential;

    /// <summary>Gets the <see cref="LinkStateBox.Round"/> the dial began in.</summary>
    internal int Round { get; } = round;

    /// <summary>Gets the loopback port of the forward.</summary>
    internal int LocalPort => Forward.LocalPort;

    /// <summary>Lets the forward and the session go, on the side. Safe to call twice.</summary>
    internal void Release()
    {
        if (Interlocked.Exchange(ref _released, 1) == 0)
        {
            SideDispose.Of(Forward, Session);
        }
    }
}

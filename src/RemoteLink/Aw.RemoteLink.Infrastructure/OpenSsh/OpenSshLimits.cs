namespace Aw.RemoteLink.Infrastructure.OpenSsh;

/// <summary>The waits around the ssh program.</summary>
internal static class OpenSshLimits
{
    /// <summary>How long a connect may take in all. It leaves time for a jump host and for a touch on a security key.</summary>
    internal static readonly TimeSpan Connect = TimeSpan.FromSeconds(60);

    /// <summary>How often a connect looks for the control socket.</summary>
    internal static readonly TimeSpan Look = TimeSpan.FromMilliseconds(50);

    /// <summary>How long the master gets for an answer on the control socket. It is on this computer, so this is short.</summary>
    internal static readonly TimeSpan Control = TimeSpan.FromSeconds(2);

    /// <summary>How long the check of a new forward waits for the computer.</summary>
    internal static readonly TimeSpan ForwardCheck = TimeSpan.FromSeconds(10);

    /// <summary>How long ssh gets to close the local connection, or to say why, after the computer turned it down.</summary>
    internal static readonly TimeSpan ForwardClose = TimeSpan.FromMilliseconds(200);

    /// <summary>The longest control path: macOS takes 104 bytes with the closing zero, and ssh adds 17 characters while it makes the socket.</summary>
    internal const int SocketPath = 104 - 1 - 17;

    /// <summary>How many local ports a forward tries: another program can take a free port first.</summary>
    internal const int PortTries = 5;
}

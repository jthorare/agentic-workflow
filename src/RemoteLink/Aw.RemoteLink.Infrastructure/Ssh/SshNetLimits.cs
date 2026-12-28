namespace Aw.RemoteLink.Infrastructure.Ssh;

/// <summary>The waits of the in-process ssh client.</summary>
internal static class SshNetLimits
{
    /// <summary>How long one step of a connect may wait: the TCP connect, the key exchange, one sign-in method.</summary>
    internal static readonly TimeSpan ConnectStep = TimeSpan.FromSeconds(15);

    /// <summary>How long a close of a live session or forward is waited for. The port promises a short limit.</summary>
    internal static readonly TimeSpan Close = TimeSpan.FromSeconds(2);

    /// <summary>How often a live session looks if the computer said goodbye.</summary>
    internal static readonly TimeSpan Look = TimeSpan.FromSeconds(1);

    /// <summary>How long each step of the check of a new forward may take.</summary>
    internal static readonly TimeSpan ForwardCheck = TimeSpan.FromSeconds(10);

    /// <summary>How long the library gets to close the local connection after the computer turned it down.</summary>
    internal static readonly TimeSpan ForwardClose = TimeSpan.FromMilliseconds(200);
}

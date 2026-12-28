using System.Net;
using System.Net.Sockets;

namespace Aw.Sindri.Host.Remote;

/// <summary>
/// Looks at loopback ports. <see cref="Answers"/> is how 'sindri doctor' sees that the remote port is open without asking serve. <see cref="Held"/> and <see cref="Free"/>
/// are the looks before a bind. They bind and never listen: a listening socket lives on for an instant in every process this one starts (the copy closes at its exec),
/// and whoever binds the port in that instant is refused, here Kestrel with the remote port (#6572). On Linux a socket that was only bound refuses no listener.
/// </summary>
internal static class LoopbackPortProbe
{
    private static readonly TimeSpan _wait = TimeSpan.FromMilliseconds(500);

    internal static async ValueTask<bool> Answers(int port, CancellationToken cancellationToken)
    {
        using var client = new TcpClient(AddressFamily.InterNetwork);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(_wait);
        try
        {
            await client.ConnectAsync(IPAddress.Loopback, port, limit.Token).ConfigureAwait(false);
            return true;
        }
        catch (Exception e) when (e is SocketException or OperationCanceledException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return false;
        }
    }

    /// <summary>Whether a bind of <paramref name="port"/> on loopback would be refused now: asked before Kestrel is told to bind, so a port another program holds is an answer at once.</summary>
    /// <param name="port">The port.</param>
    /// <returns>True when something holds it.</returns>
    internal static bool Held(int port)
    {
        using var look = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            look.Bind(new IPEndPoint(IPAddress.Loopback, port));
            return false;
        }
        catch (SocketException)
        {
            return true;
        }
    }

    /// <summary>A loopback port the system says nothing holds.</summary>
    /// <returns>The port.</returns>
    internal static int Free()
    {
        using var look = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        look.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        return look.LocalEndPoint is IPEndPoint bound ? bound.Port : throw new InvalidOperationException("the system named no port for a bound socket");
    }
}

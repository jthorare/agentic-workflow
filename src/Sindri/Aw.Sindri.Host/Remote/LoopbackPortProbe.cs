using System.Net;
using System.Net.Sockets;

namespace Aw.Sindri.Host.Remote;

/// <summary>Whether something accepts a TCP connection on a loopback port: how 'sindri doctor' sees that the remote port is open without asking serve.</summary>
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
}

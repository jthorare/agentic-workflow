using System.Net.Sockets;

namespace Aw.RemoteLink.Infrastructure.Ssh;

/// <summary>What the first read of a forwarded connection shows.</summary>
internal static class FirstRead
{
    /// <summary>Reads one byte, for at most <paramref name="limit"/>.</summary>
    internal static async ValueTask<Ending> Of(TcpClient connection, TimeSpan limit, TimeProvider clock, CancellationToken cancellationToken)
    {
        using var late = new CancellationTokenSource(limit, clock);
        using var ends = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, late.Token);
        try
        {
            return await connection.GetStream().ReadAsync(new byte[1], ends.Token).ConfigureAwait(false) == 0 ? Ending.Closed : Ending.Spoke;
        }
        catch (IOException)
        {
            return Ending.Closed;
        }
        catch (OperationCanceledException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Ending.Open;
        }
    }
}

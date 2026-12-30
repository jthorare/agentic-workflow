using System.Net.Sockets;

namespace Aw.Sindri.Infrastructure.Workshop.Proxy;

internal static class WebSocketTunnel
{
    private const int BufferSize = 16_384;

    internal static async ValueTask RelayAsync(BufferedSocketStream client, BufferedSocketStream upstream, CancellationToken cancellationToken)
    {
        if (!client.BufferedRemaining.IsEmpty)
        {
            await upstream.Inner.WriteAsync(client.BufferedRemaining, cancellationToken).ConfigureAwait(false);
            await upstream.Inner.FlushAsync(cancellationToken).ConfigureAwait(false);
            client.ConsumeBuffered();
        }

        if (!upstream.BufferedRemaining.IsEmpty)
        {
            await client.Inner.WriteAsync(upstream.BufferedRemaining, cancellationToken).ConfigureAwait(false);
            await client.Inner.FlushAsync(cancellationToken).ConfigureAwait(false);
            upstream.ConsumeBuffered();
        }

        var c2u = PumpAsync(client.Inner, upstream.Inner, cancellationToken);
        var u2c = PumpAsync(upstream.Inner, client.Inner, cancellationToken);
        await Task.WhenAll(c2u, u2c).ConfigureAwait(false);
    }

    private static async Task PumpAsync(NetworkStream source, NetworkStream destination, CancellationToken cancellationToken)
    {
        var buffer = new byte[BufferSize];
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            _ = ex;
        }
        finally
        {
            ShutdownSendQuietly(destination);
        }
    }

    private static void ShutdownSendQuietly(NetworkStream stream)
    {
        try
        {
            stream.Socket.Shutdown(SocketShutdown.Send);
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
        {
            _ = ex;
        }
    }
}

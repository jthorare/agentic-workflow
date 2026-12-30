using System.Net.Sockets;

namespace Aw.Sindri.Infrastructure.Workshop.Proxy;

internal sealed class ProxyConnection(int listenPort, string expectedToken, ProxyForwarder forwarder)
{
    private static readonly SimpleHttpResponse _forbidden = new(403, "Forbidden", "Forbidden");
    private static readonly SimpleHttpResponse _badRequest = new(400, "Bad Request", "Bad Request");
    private static readonly SimpleHttpResponse _bootstrapRedirect = new(302, "Found", string.Empty, "text/plain; charset=utf-8", CloseConnection: false);

    internal async Task ServeAsync(TcpClient client, CancellationToken cancellationToken)
    {
        var stream = new BufferedSocketStream(client.GetStream());
        try
        {
            await ProcessRequestsAsync(stream, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            await WriteErrorQuietlyAsync(stream.Inner, _badRequest, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            _ = ex;
        }
    }

    private async Task ProcessRequestsAsync(BufferedSocketStream stream, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var head = await HttpWire.ReadRequestHeadAsync(stream, cancellationToken).ConfigureAwait(false);
            if (head is null || !await HandleOneRequestAsync(stream, head, cancellationToken).ConfigureAwait(false))
            {
                return;
            }
        }
    }

    private async ValueTask<bool> HandleOneRequestAsync(BufferedSocketStream stream, HttpRequestHead head, CancellationToken cancellationToken)
    {
        if (!ProxyAuth.IsValidHost(head, listenPort) || !ProxyAuth.IsValidOrigin(head, listenPort))
        {
            await HttpWire.WriteSimpleResponseAsync(stream.Inner, _forbidden, extraHeaders: null, cancellationToken).ConfigureAwait(false);
            return false;
        }

        if (ProxyAuth.TryMatchBootstrap(head, out var bootstrapToken))
        {
            return await HandleBootstrapAsync(stream.Inner, head, bootstrapToken, cancellationToken).ConfigureAwait(false);
        }

        if (!ProxyAuth.HasValidToken(head, expectedToken))
        {
            await HttpWire.WriteSimpleResponseAsync(stream.Inner, _forbidden, extraHeaders: null, cancellationToken).ConfigureAwait(false);
            return false;
        }

        return await ForwardAuthenticatedAsync(stream, head, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<bool> ForwardAuthenticatedAsync(BufferedSocketStream stream, HttpRequestHead head, CancellationToken cancellationToken)
    {
        if (head.IsWebSocketUpgrade())
        {
            await forwarder.ForwardWebSocketAsync(stream, head, cancellationToken).ConfigureAwait(false);
            return false;
        }

        var body = await HttpWire.ReadRequestBodyAsync(stream, head, HttpWire.MaxRequestBodyBytes, cancellationToken).ConfigureAwait(false);
        return await forwarder.ForwardHttpAsync(stream, head, body, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<bool> HandleBootstrapAsync(NetworkStream client, HttpRequestHead head, string? token, CancellationToken cancellationToken)
    {
        if (!ProxyAuth.ConstantTimeEquals(token, expectedToken))
        {
            await HttpWire.WriteSimpleResponseAsync(client, _forbidden, extraHeaders: null, cancellationToken).ConfigureAwait(false);
            return false;
        }

        KeyValuePair<string, string>[] headers =
        [
            new("Location", "/"),
            new("Cache-Control", "no-store"),
            new("Set-Cookie", ProxyAuth.BuildBootstrapCookieHeader(expectedToken)),
        ];
        await HttpWire.WriteSimpleResponseAsync(client, _bootstrapRedirect, headers, cancellationToken).ConfigureAwait(false);
        return !head.WantsClose();
    }

    private static async ValueTask WriteErrorQuietlyAsync(NetworkStream client, SimpleHttpResponse response, CancellationToken cancellationToken)
    {
        try
        {
            await HttpWire.WriteSimpleResponseAsync(client, response, extraHeaders: null, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            _ = ex;
        }
    }
}

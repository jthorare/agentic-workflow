using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Aw.Workshop.Tests.Proxy;

internal sealed class UpstreamTestServer : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly ConcurrentBag<TcpClient> _clients = [];
    private readonly ConcurrentQueue<UpstreamObservedRequest> _requests = new();
    private readonly Task _acceptLoop;
    private int _disposed;
    private readonly TaskCompletionSource _sseRelease = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal UpstreamTestServer()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _acceptLoop = Task.Run(AcceptLoop, _cts.Token);
    }

    internal int Port { get; }

    internal IReadOnlyList<UpstreamObservedRequest> Requests => [.. _requests];

    internal void ReleaseSseSecondEvent() => _sseRelease.TrySetResult();

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        await _cts.CancelAsync();
        _listener.Stop();
        while (_clients.TryTake(out var client))
        {
            client.Dispose();
        }

        try
        {
            await _acceptLoop;
        }
        catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            _ = e;
        }

        _cts.Dispose();
    }

    private async Task AcceptLoop()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_cts.Token);
            }
            catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                break;
            }

            _clients.Add(client);
            _ = Task.Run(() => ServeClient(client), _cts.Token);
        }
    }

    private async Task ServeClient(TcpClient client)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                var request = await ReadRequest(stream, _cts.Token);
                if (request is null)
                {
                    return;
                }

                _requests.Enqueue(request);
                if (request.Headers.TryGetValue("Upgrade", out var upgrade) && string.Equals(upgrade, "websocket", StringComparison.OrdinalIgnoreCase))
                {
                    await UpstreamWebSocketEcho.HandleAsync(stream, request, _cts.Token);
                }
                else if (request.Path.StartsWith("/events", StringComparison.Ordinal))
                {
                    await HandleSse(stream, _cts.Token);
                }
                else
                {
                    await HandleHttp(stream, request, _cts.Token);
                }
            }
            catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
            {
                _ = e;
            }
        }
    }

    private static async Task HandleHttp(NetworkStream stream, UpstreamObservedRequest request, CancellationToken ct)
    {
        var body = string.IsNullOrEmpty(request.Body) ? $"ok:{request.Method}:{request.Path}" : $"echo:{request.Body}";
        var bytes = Encoding.UTF8.GetBytes(body);
        var head = string.Create(CultureInfo.InvariantCulture, $"HTTP/1.1 200 OK\r\nContent-Type: text/plain\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n\r\n");
        if (request.Path.StartsWith("/early", StringComparison.Ordinal))
        {
            await stream.WriteAsync("HTTP/1.1 103 Early Hints\r\nLink: </app.css>; rel=preload\r\n\r\n"u8.ToArray(), ct);
        }

        await stream.WriteAsync(Encoding.ASCII.GetBytes(head), ct);
        await stream.WriteAsync(bytes, ct);
        await stream.FlushAsync(ct);
    }

    private async Task HandleSse(NetworkStream stream, CancellationToken ct)
    {
        var head = "HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nCache-Control: no-cache\r\nTransfer-Encoding: chunked\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head), ct);
        await WriteChunk(stream, "data: tick-1\n\n", ct);
        await _sseRelease.Task.WaitAsync(ct);
        await WriteChunk(stream, "data: tick-2\n\n", ct);
        await stream.WriteAsync(Encoding.ASCII.GetBytes("0\r\n\r\n"), ct);
        await stream.FlushAsync(ct);
    }

    private static async Task WriteChunk(NetworkStream stream, string payload, CancellationToken ct)
    {
        var data = Encoding.UTF8.GetBytes(payload);
        var prefix = $"{data.Length:x}\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(prefix), ct);
        await stream.WriteAsync(data, ct);
        await stream.WriteAsync("\r\n"u8.ToArray(), ct);
        await stream.FlushAsync(ct);
    }

    private static async Task<UpstreamObservedRequest?> ReadRequest(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[8192];
        var total = 0;
        var split = -1;
        while (split < 0 && total < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total), ct);
            if (read == 0)
            {
                return null;
            }

            total += read;
            split = buffer.AsSpan(0, total).IndexOf("\r\n\r\n"u8);
        }

        if (split < 0)
        {
            return null;
        }

        var lines = Encoding.ASCII.GetString(buffer, 0, split).Split("\r\n", StringSplitOptions.None);
        var parts = lines[0].Split(' ', 3);
        var headers = ParseHeaders(lines);
        var bodyStart = split + 4;
        var contentLength = headers.TryGetValue("Content-Length", out var rawLen) && int.TryParse(rawLen, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
        var bodyBytes = await ReadBody(stream, buffer.AsMemory(bodyStart, total - bodyStart), contentLength, ct);
        return new UpstreamObservedRequest(parts[0], parts[1], headers, Encoding.UTF8.GetString(bodyBytes));
    }

    private static Dictionary<string, string> ParseHeaders(string[] lines)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 1; i < lines.Length; i++)
        {
            var colon = lines[i].IndexOf(':', StringComparison.Ordinal);
            if (colon > 0)
            {
                headers[lines[i][..colon].Trim()] = lines[i][(colon + 1)..].Trim();
            }
        }

        return headers;
    }

    private static async Task<byte[]> ReadBody(NetworkStream stream, ReadOnlyMemory<byte> initial, int contentLength, CancellationToken ct)
    {
        if (contentLength <= 0)
        {
            return [];
        }

        var result = new byte[contentLength];
        var have = Math.Min(contentLength, initial.Length);
        if (have > 0)
        {
            initial[..have].CopyTo(result);
        }

        while (have < contentLength)
        {
            var read = await stream.ReadAsync(result.AsMemory(have, contentLength - have), ct);
            if (read == 0)
            {
                break;
            }

            have += read;
        }

        return result;
    }
}

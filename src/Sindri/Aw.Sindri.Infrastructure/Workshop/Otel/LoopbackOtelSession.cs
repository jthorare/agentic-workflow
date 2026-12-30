using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Sindri.Core.Workshop.Otel;

namespace Aw.Sindri.Infrastructure.Workshop.Otel;

/// <summary>Owns one bound loopback TCP listener, accept loop, bounded span ring, and correlator.</summary>
internal sealed class LoopbackOtelSession : IAsyncDisposable
{
    private const string TracesPath = "/v1/traces";
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(OtlpJsonContext.Default);
    private static readonly TimeSpan _requestTimeout = TimeSpan.FromSeconds(10);

    private readonly TcpListener _listener;
    private readonly WorkshopSpanRingBuffer _ring;
    private readonly byte[] _tokenHash;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _acceptLoop;

    internal LoopbackOtelSession(TcpListener listener, int port, string token, int capacity)
    {
        _listener = listener;
        Port = port;
        _ring = new WorkshopSpanRingBuffer(capacity);
        Correlator = new WorkshopXRayCorrelator(_ring);
        _tokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        _acceptLoop = Task.Run(AcceptLoopAsync, CancellationToken.None);
    }

    internal int Port { get; }

    internal IWorkshopXRayCorrelator Correlator { get; }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        _listener.Stop();
        try
        {
            await _acceptLoop.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // normal shutdown
        }
        finally
        {
            _listener.Dispose();
            _stop.Dispose();
        }
    }

    private async Task AcceptLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
            }
            catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                break;
            }

            await HandleClientAsync(client).ConfigureAwait(false);
        }
    }

    private async Task HandleClientAsync(TcpClient client)
    {
        using (client)
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token))
        {
            timeout.CancelAfter(_requestTimeout);
            try
            {
                var stream = client.GetStream();
                await using (stream.ConfigureAwait(false))
                {
                    await ProcessConnectionAsync(stream, timeout.Token).ConfigureAwait(false);
                }
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // dropped, timed-out, or malformed client connection must never terminate the accept loop
                _ = e.HResult;
            }
        }
    }

    private async Task ProcessConnectionAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        using var leftover = new MemoryStream();
        var request = await LoopbackOtelHttp.ReadHeadersAsync(stream, leftover, cancellationToken).ConfigureAwait(false);
        if (request is null)
        {
            await LoopbackOtelHttp.WriteResponseAsync(stream, 400, "Bad Request", "{\"error\":\"malformed request\"}", cancellationToken).ConfigureAwait(false);
            return;
        }

        if (ValidateRequest(request) is { } rejection)
        {
            await LoopbackOtelHttp.WriteResponseAsync(stream, rejection.Status, rejection.Reason, rejection.Body, cancellationToken).ConfigureAwait(false);
            return;
        }

        await IngestBodyAsync(stream, leftover, request, cancellationToken).ConfigureAwait(false);
    }

    private (int Status, string Reason, string Body)? ValidateRequest(OtelHttpRequest request)
    {
        var host = request.Headers.GetValueOrDefault("Host");
        if (!LoopbackOtelHttp.IsLoopbackHost(host, Port) || !LoopbackOtelHttp.IsAllowedOrigin(request.Headers.GetValueOrDefault("Origin")))
        {
            return (403, "Forbidden", "{\"error\":\"loopback host and origin required\"}");
        }

        if (!LoopbackOtelHttp.IsValidBearerToken(request.Headers.GetValueOrDefault("Authorization"), _tokenHash))
        {
            return (401, "Unauthorized", "{\"error\":\"invalid bearer token\"}");
        }

        if (!string.Equals(request.Path, TracesPath, StringComparison.Ordinal))
        {
            return (404, "Not Found", "{\"error\":\"not found\"}");
        }

        if (!string.Equals(request.Method, "POST", StringComparison.OrdinalIgnoreCase))
        {
            return (405, "Method Not Allowed", "{\"error\":\"method not allowed\"}");
        }

        return null;
    }

    private async Task IngestBodyAsync(NetworkStream stream, MemoryStream leftover, OtelHttpRequest request, CancellationToken cancellationToken)
    {
        var (status, body) = await LoopbackOtelBody.ReadAsync(stream, leftover, request.Headers, cancellationToken).ConfigureAwait(false);
        if (status != 200 || body is null)
        {
            var reason = status == 413 ? "Payload Too Large" : "Bad Request";
            await LoopbackOtelHttp.WriteResponseAsync(stream, status, reason, "{\"error\":\"invalid payload\"}", cancellationToken).ConfigureAwait(false);
            return;
        }

        var decoded = AwJson.Deserialize<OtlpWireRequest>(body, _json);
        if (decoded.IsError)
        {
            await LoopbackOtelHttp.WriteResponseAsync(stream, 400, "Bad Request", "{\"error\":\"invalid otlp json\"}", cancellationToken).ConfigureAwait(false);
            return;
        }

        _ring.AddRange(OtlpPayloadParser.Parse(decoded.Value));
        await LoopbackOtelHttp.WriteResponseAsync(stream, 200, "OK", "{}", cancellationToken).ConfigureAwait(false);
    }
}

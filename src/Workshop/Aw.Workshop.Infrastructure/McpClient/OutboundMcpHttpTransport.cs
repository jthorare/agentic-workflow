using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text;
using Aw.Kernel;
using Aw.Workshop.Core.McpClient;
using Aw.Workshop.Core;

namespace Aw.Workshop.Infrastructure.McpClient;

/// <summary>Bounded non-redirecting Streamable HTTP JSON-RPC helper for <see cref="OutboundMcpClient"/>.</summary>
internal sealed class OutboundMcpHttpTransport : IDisposable
{
    internal const string ProtocolVersion = "2025-06-18";
    private readonly HttpClient _client;
    private readonly bool _ownsClient;

    internal OutboundMcpHttpTransport(HttpClient? client = null)
    {
        _ownsClient = client is null;
        _client = client ?? CreateClient();
    }

    internal async ValueTask<Result<(JsonElement Result, string? SessionHeader)>> RpcAsync(HttpRpcCall call, CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(call.Timeout);
        try
        {
            using var request = BuildRequest(call);
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
            return await ReadResponseAsync(response, call, cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return WorkshopErrors.WorkshopMcpCallFailed.With($"MCP HTTP call '{call.Method}' timed out");
        }
        catch (Exception e) when (e is HttpRequestException or InvalidOperationException or IOException or UriFormatException)
        {
            return WorkshopErrors.WorkshopMcpCallFailed.With($"MCP HTTP call '{call.Method}' failed: {e.Message}");
        }
    }

    public void Dispose()
    {
        if (_ownsClient)
        {
            _client.Dispose();
        }
    }

#pragma warning disable CA2000 // why: HttpClient owns the handler via disposeHandler: true
    private static HttpClient CreateClient() =>
        new(new SocketsHttpHandler { AllowAutoRedirect = false }, disposeHandler: true);
#pragma warning restore CA2000

    private static HttpRequestMessage BuildRequest(HttpRpcCall call)
    {
        var idText = call.RpcId.ToString(CultureInfo.InvariantCulture);
        var body = $"{{\"jsonrpc\":\"2.0\",\"id\":{idText},\"method\":\"{JsonEncodedText.Encode(call.Method)}\",\"params\":{call.ParamsJson}}}";
        var request = new HttpRequestMessage(HttpMethod.Post, call.Url) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        _ = request.Headers.TryAddWithoutValidation("Accept", "application/json, text/event-stream");
        _ = request.Headers.TryAddWithoutValidation("MCP-Protocol-Version", ProtocolVersion);
        if (!string.IsNullOrWhiteSpace(call.SessionHeader))
        {
            _ = request.Headers.TryAddWithoutValidation("Mcp-Session-Id", call.SessionHeader);
        }

        if (!string.IsNullOrWhiteSpace(call.AuthHeader))
        {
            _ = request.Headers.TryAddWithoutValidation("Authorization", call.AuthHeader);
        }

        return request;
    }

    private static async ValueTask<Result<(JsonElement Result, string? SessionHeader)>> ReadResponseAsync(
        HttpResponseMessage response,
        HttpRpcCall call,
        CancellationToken cancellationToken)
    {
        var status = (int)response.StatusCode;
        if (status is >= 300 and < 400)
        {
            return WorkshopErrors.WorkshopMcpCallFailed.With(
                string.Create(CultureInfo.InvariantCulture,
                    $"MCP HTTP redirect ({status}) blocked (redirects disabled)"));
        }

        if (status is < 200 or >= 300)
        {
            return WorkshopErrors.WorkshopMcpCallFailed.With(string.Create(CultureInfo.InvariantCulture, $"MCP HTTP status {status} on '{call.Method}'"));
        }

        var nextSession = ReadHeader(response.Headers, "Mcp-Session-Id") ?? call.SessionHeader;
        var payload = await ReadStreamedPayloadAsync(response.Content, call.RpcId, cancellationToken).ConfigureAwait(false);
        var parsed = ParseRpcPayload(payload, call.Method);
        return parsed.IsError ? parsed.Error : (parsed.Value, nextSession);
    }

    private static async Task<string> ReadStreamedPayloadAsync(HttpContent content, long rpcId, CancellationToken cancellationToken)
    {
        var reader = new SseRpcFrameReader(rpcId);
        var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            var buffer = new byte[4096];
            while (true)
            {
                var read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (read == 0 || !reader.Feed(buffer.AsSpan(0, read)))
                {
                    break;
                }
            }

            return reader.Finish();
        }
    }

    private static Result<JsonElement> ParseRpcPayload(string payload, string method)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return WorkshopErrors.WorkshopMcpCallFailed.With($"unreadable empty MCP HTTP response for '{method}'");
        }

        try
        {
            using var doc = JsonDocument.Parse(payload);
            if (doc.RootElement.TryGetProperty("error", out var errEl))
            {
                var msg = errEl.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : "MCP RPC error";
                return WorkshopErrors.WorkshopMcpCallFailed.With($"MCP RPC error on '{method}': {msg}");
            }

            return doc.RootElement.TryGetProperty("result", out var resEl)
                ? resEl.Clone()
                : WorkshopErrors.WorkshopMcpCallFailed.With($"missing JSON-RPC result on '{method}'");
        }
        catch (JsonException e)
        {
            return WorkshopErrors.WorkshopMcpCallFailed.With($"invalid JSON-RPC response on '{method}': {e.Message}");
        }
    }

    private static string? ReadHeader(HttpResponseHeaders headers, string name) =>
        headers.TryGetValues(name, out var values) ? values.FirstOrDefault() : null;
}

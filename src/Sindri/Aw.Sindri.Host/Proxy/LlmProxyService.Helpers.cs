using System.Buffers;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Host.Proxy;

internal sealed partial class LlmProxyService
{
    public static bool IsAllowedPath(string provider, string path, out Uri upstreamBase, out string normalizedPath)
    {
        normalizedPath = "/" + path.TrimStart('/');
        if (string.Equals(provider, "anthropic", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(normalizedPath, "/v1/messages", StringComparison.Ordinal))
        {
            upstreamBase = _anthropicBaseUri;
            return true;
        }

        if (string.Equals(provider, "openai", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(normalizedPath, "/v1/responses", StringComparison.Ordinal))
        {
            upstreamBase = _openAiBaseUri;
            return true;
        }

        upstreamBase = _anthropicBaseUri;
        return false;
    }

    private static void CopyResponseHeaders(HttpContext context, HttpResponseMessage upstreamResp)
    {
        context.Response.StatusCode = (int)upstreamResp.StatusCode;
        foreach (var header in upstreamResp.Headers)
        {
            context.Response.Headers[header.Key] = header.Value.ToArray();
        }

        foreach (var header in upstreamResp.Content.Headers)
        {
            context.Response.Headers[header.Key] = header.Value.ToArray();
        }

        _ = context.Response.Headers.Remove("transfer-encoding");
    }

    private static async Task<ModelTokens?> StreamResponseBodyAsync(
        HttpContext context,
        HttpResponseMessage upstreamResp,
        CancellationToken cancellationToken)
    {
        var respStream = await upstreamResp.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (respStream.ConfigureAwait(false))
        {
            using var idle = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var usage = new ProxyUsage(string.Equals(upstreamResp.Content.Headers.ContentType?.MediaType, "text/event-stream", StringComparison.OrdinalIgnoreCase));
            var buffer = new byte[16 * 1024];
            long totalBytes = 0;
            while (true)
            {
                idle.CancelAfter(TimeSpan.FromSeconds(120));
                var read = await respStream.ReadAsync(buffer, idle.Token).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                totalBytes += read;
                if (totalBytes > MaxResponseStreamBytes)
                {
                    throw new InvalidDataException("Response exceeds stream limit.");
                }

                usage.Feed(buffer.AsSpan(0, read));
                await context.Response.Body.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }

            return usage.Finish();
        }
    }

    private static void CopySafeHeaders(HttpRequest source, HttpRequestMessage target, string provider, string secret)
    {
        foreach (var header in source.Headers)
        {
            if (header.Key.Equals("Accept", StringComparison.OrdinalIgnoreCase) || header.Key.StartsWith("anthropic-", StringComparison.OrdinalIgnoreCase) ||
                header.Key.Equals("OpenAI-Beta", StringComparison.OrdinalIgnoreCase))
            {
                _ = target.Headers.TryAddWithoutValidation(header.Key, [.. header.Value]);
            }
        }

        if (string.Equals(provider, "anthropic", StringComparison.OrdinalIgnoreCase))
        {
            _ = target.Headers.TryAddWithoutValidation("x-api-key", secret);
        }
        else
        {
            target.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        }
    }

    private static async Task CopyBoundedAsync(Stream source, Stream destination, long maxBytes, CancellationToken cancellationToken)
    {
        var buffer = new byte[16 * 1024];
        long total = 0;
        while (true)
        {
            var read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            total += read;
            if (total > maxBytes)
            {
                throw new InvalidDataException("Request body exceeds 10 MiB cap.");
            }

            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task WriteErrorAsync(HttpContext context, int statusCode, string code, string message)
    {
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json";
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new Utf8JsonWriter(buffer);
        await using (writer.ConfigureAwait(false))
        {
            writer.WriteStartObject();
            writer.WriteStartObject("error");
            writer.WriteString("code", code);
            writer.WriteString("message", message);
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        await context.Response.WriteAsync(Encoding.UTF8.GetString(buffer.WrittenSpan), context.RequestAborted).ConfigureAwait(false);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "SND-API-008 {Method} refused: Origin header on proxy")]
    private static partial void LogOriginRefused(ILogger logger, string method);

    [LoggerMessage(Level = LogLevel.Warning, Message = "SND-AUTH-003 proxy refused for launch '{LaunchId}'")]
    private static partial void LogAuthRefused(ILogger logger, string launchId);
}

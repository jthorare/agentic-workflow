using System.Buffers;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Host.Proxy;

internal sealed partial class LlmProxyService
{
    // A Claude subscription's OAuth access token goes in Authorization with this beta flag; an API key goes in x-api-key.
    private const string SubscriptionTokenPrefix = "sk-ant-oat";
    private const string SubscriptionBeta = "oauth-2025-04-20";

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

    private async Task<ModelTokens?> StreamResponseBodyAsync(
        HttpContext context,
        HttpResponseMessage upstreamResp,
        CancellationToken cancellationToken)
    {
        var respStream = await upstreamResp.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (respStream.ConfigureAwait(false))
        {
            using var idle = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var usage = usageFactory(string.Equals(upstreamResp.Content.Headers.ContentType?.MediaType, "text/event-stream", StringComparison.OrdinalIgnoreCase));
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

        if (!string.Equals(provider, "anthropic", StringComparison.OrdinalIgnoreCase))
        {
            target.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        }
        else if (secret.StartsWith(SubscriptionTokenPrefix, StringComparison.Ordinal))
        {
            target.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
            if (!source.Headers["anthropic-beta"].Any(static value => value?.Contains(SubscriptionBeta, StringComparison.Ordinal) == true))
            {
                _ = target.Headers.TryAddWithoutValidation("anthropic-beta", SubscriptionBeta);
            }
        }
        else
        {
            _ = target.Headers.TryAddWithoutValidation("x-api-key", secret);
        }
    }

    private static async Task<long?> PrepareRequestAsync(HttpContext context, HttpRequestMessage request, string provider, MemoryStream body)
    {
        MediaTypeHeaderValue? contentType = null;
        if (context.Request.ContentType is { } raw && !MediaTypeHeaderValue.TryParse(raw, out contentType))
        {
            await WriteErrorAsync(context, StatusCodes.Status400BadRequest, "SND-PROXY-002", "Invalid Content-Type").ConfigureAwait(false);
            return null;
        }

        try
        {
            await CopyBoundedAsync(context.Request.Body, body, MaxRequestBodyBytes, context.RequestAborted).ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            await WriteErrorAsync(context, StatusCodes.Status413PayloadTooLarge, "SND-PROXY-002", "Request body exceeds 10 MiB cap").ConfigureAwait(false);
            return null;
        }

        var worst = WorstCost(body.GetBuffer().AsMemory(0, (int)body.Length), provider);
        if (worst is null)
        {
            await WriteErrorAsync(context, StatusCodes.Status400BadRequest, "SND-PROXY-002", "A priced model and valid token limit are required").ConfigureAwait(false);
            return null;
        }

        body.Position = 0;
        request.Content = new StreamContent(body);
        request.Content.Headers.ContentType = contentType;
        return worst;
    }

    // A byte bounds a text token. Reserve the full context for media, references, tools
    // and other provider-expanded inputs whose cost cannot be inferred from wire bytes.
    private static long? WorstCost(ReadOnlyMemory<byte> body, string provider)
    {
        const int contextLimit = 1_048_576;
        try
        {
            using var document = JsonDocument.Parse(body, new JsonDocumentOptions { AllowDuplicateProperties = false });
            var root = document.RootElement;
            if (RequestPrice(root) is not { } price || root.TryGetProperty("n", out _))
            {
                return null;
            }

            var limit = string.Equals(provider, "anthropic", StringComparison.OrdinalIgnoreCase) ? "max_tokens" : "max_output_tokens";
            var output = contextLimit;
            if (root.TryGetProperty(limit, out var max) &&
                (max.ValueKind != JsonValueKind.Number || !max.TryGetInt32(out output) || output <= 0))
            {
                return null;
            }

            var input = TextInputBound(root, body.Length) ?? contextLimit;
            var inputRate = Math.Max(price.Input, Math.Max(price.CacheRead, price.CacheWrite));
            return decimal.ToInt64(decimal.Ceiling((input * inputRate) + (output * price.Output)));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static ModelPrice? RequestPrice(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty("model", out var model) &&
        model.ValueKind == JsonValueKind.String && model.GetString() is { } name ? Budgets.PriceOf(name) : null;

    private static int? TextInputBound(JsonElement root, int bytes)
    {
        // Allow a fixed envelope and per-message framing in addition to the serialized prompt.
        var tokens = bytes + 1024;
        foreach (var field in root.EnumerateObject())
        {
            switch (field.Name)
            {
                case "model" or "max_tokens" or "max_output_tokens" or "stream":
                case "input" or "system" or "instructions" when field.Value.ValueKind == JsonValueKind.String:
                    break;
                case "messages" or "input" when field.Value.ValueKind == JsonValueKind.Array:
                    foreach (var message in field.Value.EnumerateArray())
                    {
                        if (message.ValueKind != JsonValueKind.Object ||
                            message.EnumerateObject().Any(static part => part.Name is not ("role" or "content") || part.Value.ValueKind != JsonValueKind.String))
                        {
                            return null;
                        }

                        tokens += 32;
                    }

                    break;
                default:
                    return null;
            }
        }

        return tokens;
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

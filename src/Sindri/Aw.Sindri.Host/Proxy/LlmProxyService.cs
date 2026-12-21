using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Http.Headers;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Billing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Infrastructure.Telemetry;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Host.Proxy;

/// <summary>
/// Dedicated loopback LLM proxy for <c>claude-code</c> (<c>anthropic</c>) and <c>codex</c> (<c>openai</c>).
/// Authenticates via per-launch path token (<see cref="ILaunchFiles.Verify"/>), refuses <c>Origin</c>,
/// strips inbound auth/host/Sindri headers, injects upstream credentials, enforces stream/body caps,
/// and records token usage to <see cref="TelemetryDatabase"/>.
/// </summary>
public sealed partial class LlmProxyService(
    ILaunchFiles launchFiles,
    IQuotaLedgerStore quotaStore,
    TelemetryDatabase telemetryDb,
    HttpMessageInvoker upstreamInvoker,
    Func<string, string, CancellationToken, Task<string?>> secretReader,
    ILogger<LlmProxyService> logger)
{
    public const long MaxRequestBodyBytes = 10L * 1024 * 1024;
    public const long MaxResponseStreamBytes = 64L * 1024 * 1024;
    public const int MaxConcurrentStreamsPerLaunch = 8;

    public static readonly ActivitySource ActivitySource = new("Aw.Sindri.Proxy");
    public static readonly Meter Meter = new("Aw.Sindri.Proxy");
    private static readonly Counter<long> RequestsCounter = Meter.CreateCounter<long>("sindri.proxy.requests");

    private static readonly Uri AnthropicBaseUri = new("https://api.anthropic.com");
    private static readonly Uri OpenAiBaseUri = new("https://api.openai.com");

    private readonly ConcurrentDictionary<string, SemaphoreSlim> _launchSemaphores = new(StringComparer.Ordinal);

    public async Task HandleAsync(
        HttpContext context,
        string launchId,
        string launchToken,
        string provider,
        string path)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var activity = ActivitySource.StartActivity("proxy.request");
        RequestsCounter.Add(1, new KeyValuePair<string, object?>("provider", provider));

        if (context.Request.Headers.ContainsKey("Origin"))
        {
            LogOriginRefused(logger, context.Request.Method, context.Request.Path);
            await WriteErrorAsync(context, StatusCodes.Status403Forbidden, SindriErrors.OriginRefused.Code, SindriErrors.OriginRefused.Message).ConfigureAwait(false);
            return;
        }

        if (!IsAllowedPath(provider, path, out var upstreamBase, out var normalizedPath))
        {
            await WriteErrorAsync(context, StatusCodes.Status404NotFound, "SND-PROXY-001", "Path not in inference allowlist").ConfigureAwait(false);
            return;
        }

        var verifyResult = launchFiles.Verify(LaunchId.From(launchId), launchToken);
        if (verifyResult.IsFailure)
        {
            LogAuthRefused(logger, launchId);
            await WriteErrorAsync(context, StatusCodes.Status403Forbidden, SindriErrors.AuthLaunchSecret.Code, SindriErrors.AuthLaunchSecret.Message).ConfigureAwait(false);
            return;
        }

        if (context.Request.ContentLength > MaxRequestBodyBytes)
        {
            await WriteErrorAsync(context, StatusCodes.Status413PayloadTooLarge, "SND-PROXY-002", "Request body exceeds 10 MiB cap").ConfigureAwait(false);
            return;
        }

        var semaphore = _launchSemaphores.GetOrAdd(launchId, static _ => new SemaphoreSlim(MaxConcurrentStreamsPerLaunch, MaxConcurrentStreamsPerLaunch));
        if (!await semaphore.WaitAsync(0, context.RequestAborted).ConfigureAwait(false))
        {
            await WriteErrorAsync(context, StatusCodes.Status429TooManyRequests, "SND-PROXY-003", "Concurrent stream cap reached for launch").ConfigureAwait(false);
            return;
        }

        QuotaReservation? reservation = null;
        try
        {
            var reserveResult = await quotaStore.ReserveAsync(launchId, 100_000, DateTimeOffset.UtcNow, context.RequestAborted).ConfigureAwait(false);
            if (reserveResult.IsFailure)
            {
                var status = reserveResult.Error.Code == SindriErrors.QuotaUnknown.Code
                    ? StatusCodes.Status503ServiceUnavailable
                    : StatusCodes.Status429TooManyRequests;
                await WriteErrorAsync(context, status, reserveResult.Error.Code, reserveResult.Error.Message).ConfigureAwait(false);
                return;
            }

            reservation = reserveResult.Value;

            var secret = await secretReader(launchId, provider, context.RequestAborted).ConfigureAwait(false);
            if (string.IsNullOrEmpty(secret))
            {
                await WriteErrorAsync(context, StatusCodes.Status503ServiceUnavailable, SindriErrors.QuotaUnknown.Code, "Upstream credential unavailable").ConfigureAwait(false);
                return;
            }

            using var upstreamReq = new HttpRequestMessage(new HttpMethod(context.Request.Method), new Uri(upstreamBase, normalizedPath));
            CopySafeHeaders(context.Request, upstreamReq, provider, secret);

            if (context.Request.Body is not null)
            {
                using var ms = new MemoryStream();
                await CopyBoundedAsync(context.Request.Body, ms, MaxRequestBodyBytes, context.RequestAborted).ConfigureAwait(false);
                ms.Position = 0;
                upstreamReq.Content = new StreamContent(ms);
                if (!string.IsNullOrEmpty(context.Request.ContentType))
                {
                    upstreamReq.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(context.Request.ContentType);
                }

                using var upstreamResp = await upstreamInvoker.SendAsync(upstreamReq, context.RequestAborted).ConfigureAwait(false);
                context.Response.StatusCode = (int)upstreamResp.StatusCode;
                foreach (var header in upstreamResp.Headers)
                {
                    context.Response.Headers[header.Key] = header.Value.ToArray();
                }

                foreach (var header in upstreamResp.Content.Headers)
                {
                    context.Response.Headers[header.Key] = header.Value.ToArray();
                }

                context.Response.Headers.Remove("transfer-encoding");

                await using var respStream = await upstreamResp.Content.ReadAsStreamAsync(context.RequestAborted).ConfigureAwait(false);
                var buffer = new byte[16 * 1024];
                long totalBytes = 0;
                while (true)
                {
                    var read = await respStream.ReadAsync(buffer, context.RequestAborted).ConfigureAwait(false);
                    if (read == 0)
                    {
                        break;
                    }

                    totalBytes += read;
                    if (totalBytes > MaxResponseStreamBytes)
                    {
                        break;
                    }

                    var alive = await quotaStore.HeartbeatAsync(reservation.Id, DateTimeOffset.UtcNow, context.RequestAborted).ConfigureAwait(false);
                    if (!alive)
                    {
                        await quotaStore.AbortedAsync(reservation.Id, 0, DateTimeOffset.UtcNow, CancellationToken.None).ConfigureAwait(false);
                        reservation = null;
                        break;
                    }

                    await context.Response.Body.WriteAsync(buffer.AsMemory(0, read), context.RequestAborted).ConfigureAwait(false);
                }

                var requestId = upstreamResp.Headers.TryGetValues("request-id", out var reqIds)
                    ? reqIds.FirstOrDefault() ?? Guid.NewGuid().ToString("N")
                    : Guid.NewGuid().ToString("N");

                await telemetryDb.EnqueueProxyCallAsync(
                    new ProxyCallRecord(
                        requestId,
                        launchId,
                        provider,
                        "unknown",
                        0,
                        0,
                        0,
                        0,
                        0,
                        reservation?.Id.Value,
                        null,
                        DateTimeOffset.UtcNow),
                    CancellationToken.None).ConfigureAwait(false);
            }

            if (reservation is not null)
            {
                await quotaStore.SettleAsync(reservation.Id, 0, DateTimeOffset.UtcNow, CancellationToken.None).ConfigureAwait(false);
                reservation = null;
            }
        }
        finally
        {
            if (reservation is not null)
            {
                await quotaStore.AbortedAsync(reservation.Id, 0, DateTimeOffset.UtcNow, CancellationToken.None).ConfigureAwait(false);
            }

            semaphore.Release();
        }
    }

    public static bool IsAllowedPath(string provider, string path, out Uri upstreamBase, out string normalizedPath)
    {
        normalizedPath = "/" + path.TrimStart('/');
        if (string.Equals(provider, "anthropic", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(normalizedPath, "/v1/messages", StringComparison.Ordinal))
        {
            upstreamBase = AnthropicBaseUri;
            return true;
        }

        if (string.Equals(provider, "openai", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(normalizedPath, "/v1/responses", StringComparison.Ordinal))
        {
            upstreamBase = OpenAiBaseUri;
            return true;
        }

        upstreamBase = AnthropicBaseUri;
        return false;
    }

    private static void CopySafeHeaders(HttpRequest source, HttpRequestMessage target, string provider, string secret)
    {
        foreach (var header in source.Headers)
        {
            if (string.Equals(header.Key, "Authorization", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(header.Key, "x-api-key", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(header.Key, "Host", StringComparison.OrdinalIgnoreCase) ||
                header.Key.StartsWith("X-Sindri-", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            target.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray());
        }

        if (string.Equals(provider, "anthropic", StringComparison.OrdinalIgnoreCase))
        {
            target.Headers.TryAddWithoutValidation("x-api-key", secret);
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

    private static Task WriteErrorAsync(HttpContext context, int statusCode, string code, string message)
    {
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json";
        return context.Response.WriteAsync(
            System.Text.Json.JsonSerializer.Serialize(new { error = new { code, message } }),
            context.RequestAborted);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "SND-API-008 {Method} {Path} refused: Origin header on proxy")]
    private static partial void LogOriginRefused(ILogger logger, string method, PathString path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "SND-AUTH-003 proxy refused for launch '{LaunchId}'")]
    private static partial void LogAuthRefused(ILogger logger, string launchId);
}

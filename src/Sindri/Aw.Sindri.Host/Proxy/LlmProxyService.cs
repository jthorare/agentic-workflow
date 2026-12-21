using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Diagnostics.Metrics;
using System.Net.Http.Headers;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Billing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Host.Proxy;

/// <summary>
/// Dedicated loopback LLM proxy for claude-code (anthropic) and codex (openai).
/// Authenticates via per-launch path token (<see cref="ILaunchFiles.Verify"/>), refuses Origin,
/// strips inbound auth/host/Sindri headers, injects upstream credentials, enforces stream/body caps,
/// and records token usage to <see cref="IProxyCallWriter"/>.
/// </summary>
[SuppressMessage("Meziantou.Analyzer", "MA0182:Internal type is apparently never used", Justification = "Wired in subsequent proxy registration PR.")]
internal sealed partial class LlmProxyService(
    ILaunchFiles launchFiles,
    IQuotaLedgerStore quotaStore,
    IProxyCallWriter proxyCallWriter,
    HttpMessageInvoker upstreamInvoker,
    Func<string, string, CancellationToken, Task<string?>> secretReader,
    ILogger<LlmProxyService> logger)
{
    public const long MaxRequestBodyBytes = 10L * 1024 * 1024;
    public const long MaxResponseStreamBytes = 64L * 1024 * 1024;
    public const int MaxConcurrentStreamsPerLaunch = 8;

    private static readonly ActivitySource _activitySource = new("Aw.Sindri.Proxy");
    private static readonly Meter _meter = new("Aw.Sindri.Proxy");
    private static readonly Counter<long> _requestsCounter = _meter.CreateCounter<long>("sindri.proxy.requests");

    private static readonly Uri _anthropicBaseUri = new("https://api.anthropic.com");
    private static readonly Uri _openAiBaseUri = new("https://api.openai.com");

    private readonly ConcurrentDictionary<string, SemaphoreSlim> _launchSemaphores = new(StringComparer.Ordinal);

    public async Task HandleAsync(
        HttpContext context,
        string launchId,
        string launchToken,
        string provider,
        string path)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var activity = _activitySource.StartActivity("proxy.request");
        _requestsCounter.Add(1, new KeyValuePair<string, object?>("provider", provider));

        if (!await ValidateRequestAsync(context, launchId, launchToken, provider, path).ConfigureAwait(false))
        {
            return;
        }

        _ = IsAllowedPath(provider, path, out var upstreamBase, out var normalizedPath);

        var semaphore = _launchSemaphores.GetOrAdd(launchId, static _ => new SemaphoreSlim(MaxConcurrentStreamsPerLaunch, MaxConcurrentStreamsPerLaunch));
        if (!await semaphore.WaitAsync(0, context.RequestAborted).ConfigureAwait(false))
        {
            await WriteErrorAsync(context, StatusCodes.Status429TooManyRequests, "SND-PROXY-003", "Concurrent stream cap reached for launch").ConfigureAwait(false);
            return;
        }

        try
        {
            await ForwardWithQuotaAsync(context, launchId, provider, upstreamBase, normalizedPath).ConfigureAwait(false);
        }
        finally
        {
            _ = semaphore.Release();
        }
    }

    private async Task<bool> ValidateRequestAsync(
        HttpContext context,
        string launchId,
        string launchToken,
        string provider,
        string path)
    {
        if (context.Request.Headers.ContainsKey("Origin"))
        {
            LogOriginRefused(logger, context.Request.Method, context.Request.Path);
            await WriteErrorAsync(context, StatusCodes.Status403Forbidden, SindriErrors.OriginRefused.Code, "Origin header refused on proxy").ConfigureAwait(false);
            return false;
        }

        if (!IsAllowedPath(provider, path, out _, out _))
        {
            await WriteErrorAsync(context, StatusCodes.Status404NotFound, "SND-PROXY-001", "Path not in inference allowlist").ConfigureAwait(false);
            return false;
        }

        if (!LaunchId.TryFrom(launchId, out var parsedLaunchId))
        {
            LogAuthRefused(logger, launchId);
            await WriteErrorAsync(context, StatusCodes.Status403Forbidden, SindriErrors.AuthLaunchSecret.Code, "Invalid launch token").ConfigureAwait(false);
            return false;
        }

        var verifyResult = launchFiles.Verify(parsedLaunchId, new LaunchSecret(launchToken));
        if (verifyResult.IsError)
        {
            LogAuthRefused(logger, launchId);
            await WriteErrorAsync(context, StatusCodes.Status403Forbidden, SindriErrors.AuthLaunchSecret.Code, "Launch secret invalid or missing").ConfigureAwait(false);
            return false;
        }

        if (context.Request.ContentLength > MaxRequestBodyBytes)
        {
            await WriteErrorAsync(context, StatusCodes.Status413PayloadTooLarge, "SND-PROXY-002", "Request body exceeds 10 MiB cap").ConfigureAwait(false);
            return false;
        }

        return true;
    }

    private async Task ForwardWithQuotaAsync(
        HttpContext context,
        string launchId,
        string provider,
        Uri upstreamBase,
        string normalizedPath)
    {
        QuotaReservation? reservation = null;
        try
        {
            var reserveResult = await quotaStore.ReserveAsync(launchId, 100_000, DateTimeOffset.UtcNow, context.RequestAborted).ConfigureAwait(false);
            if (reserveResult.IsError)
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

            reservation = await SendAndStreamAsync(context, launchId, provider, new UpstreamTarget(upstreamBase, normalizedPath, secret), reservation).ConfigureAwait(false);
            if (reservation is not null)
            {
                _ = await quotaStore.SettleAsync(reservation.Id, 0, DateTimeOffset.UtcNow, CancellationToken.None).ConfigureAwait(false);
                reservation = null;
            }
        }
        finally
        {
            if (reservation is not null)
            {
                _ = await quotaStore.AbortedAsync(reservation.Id, 0, DateTimeOffset.UtcNow, CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    private readonly record struct UpstreamTarget(Uri BaseUri, string NormalizedPath, string Secret);

    private async Task<QuotaReservation?> SendAndStreamAsync(
        HttpContext context,
        string launchId,
        string provider,
        UpstreamTarget target,
        QuotaReservation reservation)
    {
        if (context.Request.Body is null)
        {
            return reservation;
        }

        using var ms = new MemoryStream();
        await CopyBoundedAsync(context.Request.Body, ms, MaxRequestBodyBytes, context.RequestAborted).ConfigureAwait(false);
        ms.Position = 0;

        using var upstreamReq = new HttpRequestMessage(new HttpMethod(context.Request.Method), new Uri(target.BaseUri, target.NormalizedPath));
        CopySafeHeaders(context.Request, upstreamReq, provider, target.Secret);
        upstreamReq.Content = new StreamContent(ms);
        if (!string.IsNullOrEmpty(context.Request.ContentType))
        {
            upstreamReq.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(context.Request.ContentType);
        }

        using var upstreamResp = await upstreamInvoker.SendAsync(upstreamReq, context.RequestAborted).ConfigureAwait(false);
        CopyResponseHeaders(context, upstreamResp);

        var currentReservation = await StreamResponseBodyAsync(context, upstreamResp, reservation).ConfigureAwait(false);
        var requestId = upstreamResp.Headers.TryGetValues("request-id", out var reqIds)
            ? reqIds.FirstOrDefault() ?? Guid.NewGuid().ToString("N")
            : Guid.NewGuid().ToString("N");

        await proxyCallWriter.EnqueueProxyCallAsync(
            new ProxyCallRecord(requestId, launchId, provider, "unknown", 0, 0, 0, 0, 0, currentReservation?.Id.Value, ErrorSummary: null, DateTimeOffset.UtcNow),
            CancellationToken.None).ConfigureAwait(false);

        return currentReservation;
    }
}

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net.Http.Headers;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Billing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Infrastructure.Telemetry;

namespace Aw.Sindri.Host.Proxy;

/// <summary>
/// Dedicated loopback LLM proxy for claude-code (anthropic) and codex (openai).
/// Authenticates via per-launch path token (<see cref="ILaunchFiles.Verify"/>), refuses Origin,
/// strips inbound auth/host/Sindri headers, injects upstream credentials, enforces stream/body caps,
/// and records token usage alongside settlement.
/// </summary>
internal sealed partial class LlmProxyService(
    ILaunchFiles launchFiles,
    TelemetryDatabase quotaStore,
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
            LogOriginRefused(logger, context.Request.Method);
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
        var credential = await secretReader(launchId, provider, context.RequestAborted).ConfigureAwait(false);
        if (string.IsNullOrEmpty(credential))
        {
            await WriteErrorAsync(context, StatusCodes.Status503ServiceUnavailable, SindriErrors.QuotaUnknown.Code, "Upstream credential unavailable").ConfigureAwait(false);
            return;
        }

        var result = await quotaStore.ReserveAsync(launchId, 100_000, DateTimeOffset.UtcNow, context.RequestAborted).ConfigureAwait(false);
        if (result.IsError)
        {
            var status = result.Error.Code == SindriErrors.QuotaUnknown.Code ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status429TooManyRequests;
            await WriteErrorAsync(context, status, result.Error.Code, "Quota reservation refused").ConfigureAwait(false);
            return;
        }

        await ForwardReserved(context, launchId, new UpstreamTarget(upstreamBase, normalizedPath, credential, provider), result.Value).ConfigureAwait(false);
    }

    private async Task ForwardReserved(HttpContext context, string launchId, UpstreamTarget target, QuotaReservation reservation)
    {
        using var stream = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        stream.CancelAfter(TimeSpan.FromMinutes(15));
        await ForwardWithHeartbeat(context, launchId, target, reservation, stream).ConfigureAwait(false);
    }

    private async Task ForwardWithHeartbeat(HttpContext context, string launchId, UpstreamTarget target, QuotaReservation reservation, CancellationTokenSource stream)
    {
        var renewal = Renew(reservation, stream);
        try
        {
            var call = await SendAndStreamAsync(context, launchId, target, reservation, stream.Token).ConfigureAwait(false);
            if (!await quotaStore.SettleCallAsync(reservation.Id, call, CancellationToken.None).ConfigureAwait(false))
            {
                context.Abort();
            }
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException or HttpRequestException or InvalidDataException)
        {
            var interrupted = new ProxyCallRecord(Guid.NewGuid().ToString("N"), launchId, target.Provider, "unknown", 0, 0, 0, 0,
                TelemetryDatabase.ToMicroUsd(reservation.WorstUsd), reservation.Id.Value, "Stream interrupted", DateTimeOffset.UtcNow);
            _ = await quotaStore.SettleCallAsync(reservation.Id, interrupted, CancellationToken.None).ConfigureAwait(false);
            context.Abort();
        }
        finally
        {
            await stream.CancelAsync().ConfigureAwait(false);
            await renewal.ConfigureAwait(false);
        }
    }

    private async Task Renew(QuotaReservation reservation, CancellationTokenSource stream)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        try
        {
            while (await timer.WaitForNextTickAsync(stream.Token).ConfigureAwait(false))
            {
                if (!await quotaStore.HeartbeatAsync(reservation.Id, DateTimeOffset.UtcNow, stream.Token).ConfigureAwait(false))
                {
                    await stream.CancelAsync().ConfigureAwait(false);
                    return;
                }
            }
        }
        catch (OperationCanceledException) when (stream.IsCancellationRequested)
        {
            // The request ended or reached its deadline.
        }
    }

    private readonly record struct UpstreamTarget(Uri BaseUri, string NormalizedPath, string Secret, string Provider);

    private async Task<ProxyCallRecord> SendAndStreamAsync(
        HttpContext context,
        string launchId,
        UpstreamTarget target,
        QuotaReservation reservation,
        CancellationToken cancellationToken)
    {
        using var ms = new MemoryStream();
        await CopyBoundedAsync(context.Request.Body, ms, MaxRequestBodyBytes, cancellationToken).ConfigureAwait(false);
        ms.Position = 0;

        using var upstreamReq = new HttpRequestMessage(new HttpMethod(context.Request.Method), new Uri(target.BaseUri, target.NormalizedPath));
        CopySafeHeaders(context.Request, upstreamReq, target.Provider, target.Secret);
        upstreamReq.Content = new StreamContent(ms);
        if (!string.IsNullOrEmpty(context.Request.ContentType))
        {
            upstreamReq.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(context.Request.ContentType);
        }

        using var upstreamResp = await upstreamInvoker.SendAsync(upstreamReq, cancellationToken).ConfigureAwait(false);
        CopyResponseHeaders(context, upstreamResp);

        var usage = await StreamResponseBodyAsync(context, upstreamResp, cancellationToken).ConfigureAwait(false);
        var requestId = upstreamResp.Headers.TryGetValues("request-id", out var ids) || upstreamResp.Headers.TryGetValues("x-request-id", out ids)
            ? ids.FirstOrDefault() : null;
        return Measure(requestId ?? Guid.NewGuid().ToString("N"), launchId, target.Provider, reservation, (usage, upstreamResp.IsSuccessStatusCode));
    }

    private static ProxyCallRecord Measure(string requestId, string launchId, string provider, QuotaReservation reservation, (ModelTokens? Usage, bool Success) response)
    {
        var usage = response.Usage ?? new ModelTokens("unknown", 0, 0, 0, 0);
        var spend = Budgets.Spend([usage]);
        var measured = spend.Basis == SpendBasis.PriceTable;
        var cost = measured ? spend.Usd : response.Success ? reservation.WorstUsd : 0m;
        return new ProxyCallRecord(requestId, launchId, provider, usage.Model, usage.Input, usage.Output, usage.CacheRead, usage.CacheWrite,
            TelemetryDatabase.ToMicroUsd(cost), reservation.Id.Value, measured ? null : "Usage or price unavailable", DateTimeOffset.UtcNow);
    }
}

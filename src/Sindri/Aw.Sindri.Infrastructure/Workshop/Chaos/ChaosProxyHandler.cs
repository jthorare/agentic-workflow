using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using Aw.Sindri.Core.Workshop.Chaos;

namespace Aw.Sindri.Infrastructure.Workshop.Chaos;

/// <summary>
/// HTTP proxy interceptor applying <see cref="IChaosScheduleEngine"/> rules to proxied workshop requests,
/// enforcing D5 refusals, tagging <see cref="ResourceCoverage.Uncovered"/> responses, and supporting deterministic duplication.
/// </summary>
internal sealed class ChaosProxyHandler(
    IChaosScheduleEngine engine,
    HttpMessageHandler innerHandler,
    Action<ChaosOutcome>? onOutcome = null,
    bool routedThroughProxy = true) : DelegatingHandler(innerHandler)
{
    internal const string ChaosHeader = "X-Workshop-Chaos";
    internal const string CoverageHeader = "X-Workshop-Coverage";
    internal const string DeliveriesHeader = "X-Workshop-Deliveries";

    private readonly IChaosScheduleEngine _engine = engine ?? throw new ArgumentNullException(nameof(engine));
    private readonly Action<ChaosOutcome>? _onOutcome = onOutcome;
    private readonly bool _routedThroughProxy = routedThroughProxy;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var path = request.RequestUri is { IsAbsoluteUri: true } absolute
            ? absolute.AbsolutePath
            : request.RequestUri?.OriginalString ?? "/";
        var chaosRequest = new ChaosRequest(request.Method.Method, path, request.RequestUri, _routedThroughProxy);

        var outcome = await _engine.EvaluateAsync(chaosRequest, cancellationToken).ConfigureAwait(false);
        _onOutcome?.Invoke(outcome);

        if (IsLocalOutcome(outcome.Disposition))
        {
            return BuildLocalOutcome(outcome);
        }

        return outcome.Disposition == ChaosDisposition.Duplicated
            ? await SendDuplicatedAsync(request, outcome, cancellationToken).ConfigureAwait(false)
            : await SendOnceAsync(request, outcome, cancellationToken).ConfigureAwait(false);
    }

    private static bool IsLocalOutcome(ChaosDisposition disposition) =>
        disposition is ChaosDisposition.Dropped or ChaosDisposition.Refused or ChaosDisposition.QueueFull;

    private static HttpResponseMessage BuildLocalOutcome(ChaosOutcome outcome) =>
        outcome.Disposition switch
        {
            ChaosDisposition.Dropped => BuildLocalResponse(HttpStatusCode.ServiceUnavailable, outcome, "dropped", "Request dropped by chaos rule."),
            ChaosDisposition.Refused => BuildLocalResponse(HttpStatusCode.Forbidden, outcome, "refused", outcome.RefusalReason ?? "Refused by trust guard."),
            ChaosDisposition.QueueFull => BuildLocalResponse(HttpStatusCode.TooManyRequests, outcome, "queue-full", outcome.RefusalReason ?? "Chaos hold queue full."),
            ChaosDisposition.PassThrough
            or ChaosDisposition.Delayed
            or ChaosDisposition.HeldAndReleased
            or ChaosDisposition.Duplicated
            or _ => BuildLocalResponse(HttpStatusCode.BadGateway, outcome, "unexpected", "Unexpected local chaos disposition."),
        };

    private async Task<HttpResponseMessage> SendOnceAsync(HttpRequestMessage request, ChaosOutcome outcome, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        TagResponse(response, outcome, DispositionLabel(outcome.Disposition));
        return response;
    }

    private async Task<HttpResponseMessage> SendDuplicatedAsync(HttpRequestMessage request, ChaosOutcome outcome, CancellationToken cancellationToken)
    {
        var payload = request.Content is null
            ? null
            : await request.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        var contentHeaders = request.Content?.Headers;

        HttpResponseMessage? last = null;
        try
        {
            for (var i = 0; i < outcome.DeliveryCount; i++)
            {
                using var clone = CloneRequest(request, payload, contentHeaders);
                var next = await base.SendAsync(clone, cancellationToken).ConfigureAwait(false);
                last?.Dispose();
                last = next;
            }

            if (last is null)
            {
                return BuildLocalResponse(HttpStatusCode.BadGateway, outcome, "duplicated", "No upstream response received.");
            }

            TagResponse(last, outcome, "duplicated");
            return last;
        }
        catch
        {
            last?.Dispose();
            throw;
        }
    }

    private static HttpRequestMessage CloneRequest(HttpRequestMessage source, byte[]? payload, HttpContentHeaders? contentHeaders)
    {
        var clone = new HttpRequestMessage(source.Method, source.RequestUri)
        {
            Version = source.Version,
            VersionPolicy = source.VersionPolicy,
        };
        foreach (var header in source.Headers)
        {
            _ = clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        if (payload is not null)
        {
            var body = new ByteArrayContent(payload);
            CopyContentHeaders(contentHeaders, body.Headers);
            clone.Content = body;
        }

        return clone;
    }

    private static void CopyContentHeaders(HttpContentHeaders? source, HttpContentHeaders destination)
    {
        if (source is null)
        {
            return;
        }

        foreach (var header in source)
        {
            if (string.Equals(header.Key, "Content-Length", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            _ = destination.TryAddWithoutValidation(header.Key, header.Value);
        }
    }

    private static HttpResponseMessage BuildLocalResponse(HttpStatusCode status, ChaosOutcome outcome, string label, string message)
    {
        var response = new HttpResponseMessage(status);
        try
        {
            response.Content = new StringContent(message);
            TagResponse(response, outcome, label);
            return response;
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    private static void TagResponse(HttpResponseMessage response, ChaosOutcome outcome, string label)
    {
        _ = response.Headers.Remove(ChaosHeader);
        _ = response.Headers.Remove(CoverageHeader);
        _ = response.Headers.Remove(DeliveriesHeader);
        _ = response.Headers.TryAddWithoutValidation(ChaosHeader, label);
        _ = response.Headers.TryAddWithoutValidation(CoverageHeader, outcome.Coverage == ResourceCoverage.Covered ? "covered" : "uncovered");
        _ = response.Headers.TryAddWithoutValidation(DeliveriesHeader, outcome.DeliveryCount.ToString(CultureInfo.InvariantCulture));
    }

    private static string DispositionLabel(ChaosDisposition disposition) =>
        disposition switch
        {
            ChaosDisposition.Delayed => "delayed",
            ChaosDisposition.HeldAndReleased => "held-and-released",
            ChaosDisposition.Dropped => "dropped",
            ChaosDisposition.Duplicated => "duplicated",
            ChaosDisposition.Refused => "refused",
            ChaosDisposition.QueueFull => "queue-full",
            ChaosDisposition.PassThrough => "pass-through",
            _ => "pass-through",
        };
}

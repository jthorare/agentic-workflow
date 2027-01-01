using System.Globalization;
using Aw.Kernel;

namespace Aw.Workshop.Core.HttpSurface;

/// <summary>
/// Non-web HTTP surface runner (0 WebViews): executes and replays HTTP requests and webhooks, refuses duplicate webhook
/// deliveries on Foreign or Preview targets, and flattens JSON responses into bounded JSON-path entries.
/// </summary>
/// <param name="transport">HTTP transport port.</param>
public sealed class HttpSurfaceRunner(IHttpSurfaceTransport transport) : IHttpSurfaceRunner
{
    /// <summary>Maximum recent exchanges retained in memory.</summary>
    public const int MaxRetainedExchanges = 64;

    /// <summary>Maximum extra duplicate copies allowed in one call.</summary>
    public const int MaxDuplicateCopies = 8;

    private readonly Lock _gate = new();
    private readonly Queue<HttpSurfaceExchange> _history = new();
    private long _sequence;

    /// <inheritdoc />
    public int WebViewsSpawned => 0;

    /// <inheritdoc />
    public async ValueTask<Result<IReadOnlyList<HttpSurfaceExchange>>> Execute(HttpSurfaceTarget target, HttpSurfaceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(request);
        if (Validate(target, request) is { } error)
        {
            return error;
        }

        var recorded = new List<HttpSurfaceExchange>(1 + request.DuplicateCopies);
        var total = 1 + request.DuplicateCopies;
        for (var i = 0; i < total; i++)
        {
            var reply = await transport.Send(target, request, cancellationToken).ConfigureAwait(false);
            if (reply.IsError)
            {
                return reply.Error;
            }

            recorded.Add(Record(request, reply.Value, isDuplicateCopy: i > 0));
        }

        return recorded;
    }

    /// <inheritdoc />
    public ValueTask<Result<IReadOnlyList<HttpSurfaceExchange>>> Replay(HttpSurfaceTarget target, HttpSurfaceExchange exchange, int duplicateCopies, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(exchange);
        var replay = new HttpSurfaceRequest(exchange.Method, exchange.Path, exchange.RequestBody, duplicateCopies);
        return Execute(target, replay, cancellationToken);
    }

    /// <inheritdoc />
    public Result<JsonPathEntry> InspectJsonPath(HttpSurfaceExchange exchange, string jsonPath)
    {
        ArgumentNullException.ThrowIfNull(exchange);
        if (string.IsNullOrWhiteSpace(jsonPath))
        {
            return WorkshopErrors.WorkshopHttpInvalid.With("JSON path is required");
        }

        var entry = JsonPathExtractor.Find(exchange.Paths, jsonPath);
        return entry is not null
            ? entry
            : WorkshopErrors.WorkshopJsonPathNotFound.With(
                string.Create(CultureInfo.InvariantCulture,
                    $"JSON path '{JsonPathExtractor.NormalizePath(jsonPath)}' was not found in exchange #{exchange.Sequence}"));
    }

    /// <inheritdoc />
    public IReadOnlyList<HttpSurfaceExchange> SnapshotExchanges()
    {
        lock (_gate)
        {
            return [.. _history];
        }
    }

    private static Error? Validate(HttpSurfaceTarget target, HttpSurfaceRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Method))
        {
            return WorkshopErrors.WorkshopHttpInvalid.With("HTTP method is required");
        }

        if (string.IsNullOrWhiteSpace(request.Path) || !request.Path.StartsWith('/'))
        {
            return WorkshopErrors.WorkshopHttpInvalid.With("HTTP path must start with '/'");
        }

        if (request.DuplicateCopies is < 0 or > MaxDuplicateCopies)
        {
            return WorkshopErrors.WorkshopHttpInvalid.With(
                string.Create(CultureInfo.InvariantCulture,
                    $"duplicate copies must be between 0 and {MaxDuplicateCopies}"));
        }

        if (request.DuplicateCopies > 0 && target.Tier != HttpTrustTier.Owned)
        {
            return WorkshopErrors.WorkshopDuplicateRefused.With(
                $"refused duplicate webhook delivery on {target.Tier} target '{target.BaseUrl}' (Owned world required)");
        }

        if (HasForbiddenHeader(request.Headers))
        {
            return WorkshopErrors.WorkshopHttpInvalid.With("caller-supplied Host or X-Sindri-Workshop-Token headers are refused");
        }

        return null;
    }

    private static bool HasForbiddenHeader(IReadOnlyDictionary<string, string>? headers) =>
        headers is not null
        && headers.Keys.Any(static k => string.Equals(k, "Host", StringComparison.OrdinalIgnoreCase)
            || string.Equals(k, "X-Sindri-Workshop-Token", StringComparison.OrdinalIgnoreCase));

    private HttpSurfaceExchange Record(HttpSurfaceRequest request, HttpSurfaceReply reply, bool isDuplicateCopy)
    {
        var paths = JsonPathExtractor.Flatten(reply.Body);
        lock (_gate)
        {
            var seq = ++_sequence;
            var exchange = new HttpSurfaceExchange(
                seq,
                request.Method.Trim().ToUpperInvariant(),
                request.Path,
                request.Body,
                reply.StatusCode,
                reply.DurationMs,
                reply.Body,
                reply.TraceParent,
                isDuplicateCopy,
                paths);
            while (_history.Count >= MaxRetainedExchanges)
            {
                _ = _history.Dequeue();
            }

            _history.Enqueue(exchange);
            return exchange;
        }
    }
}

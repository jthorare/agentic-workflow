using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop.HttpSurface;

/// <summary>Port: non-web HTTP surface runner with 0 WebViews, Owned-only duplicate webhook gating, and JSON-path extraction.</summary>
public interface IHttpSurfaceRunner
{
    /// <summary>Always 0: the non-web HTTP surface never spawns a WebView.</summary>
    public int WebViewsSpawned { get; }

    /// <summary>Executes an HTTP request or webhook (plus optional Owned-only duplicate deliveries) and records the exchanges.</summary>
    /// <param name="target">Validated target endpoint and trust tier.</param>
    /// <param name="request">HTTP request and optional duplicate count.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>All recorded exchanges for this execution, or an error (SND-WORKSHOP-009 when duplicating on Foreign/Preview).</returns>
    public ValueTask<Result<IReadOnlyList<HttpSurfaceExchange>>> Execute(HttpSurfaceTarget target, HttpSurfaceRequest request, CancellationToken cancellationToken);

    /// <summary>Replays a previously captured exchange, optionally with duplicate webhook copies on Owned worlds.</summary>
    /// <param name="target">Target endpoint and trust tier.</param>
    /// <param name="exchange">Exchange to replay.</param>
    /// <param name="duplicateCopies">Extra duplicate copies to send (Owned only).</param>
    /// <param name="cancellationToken">Cancels replay.</param>
    /// <returns>The newly recorded exchanges, or an error.</returns>
    public ValueTask<Result<IReadOnlyList<HttpSurfaceExchange>>> Replay(HttpSurfaceTarget target, HttpSurfaceExchange exchange, int duplicateCopies, CancellationToken cancellationToken);

    /// <summary>Inspects one extracted JSON-path field from an exchange for X-Ray or capsule checks.</summary>
    /// <param name="exchange">The exchange to inspect.</param>
    /// <param name="jsonPath">The path (for example '$.orders_count' or 'json:$.orders_count').</param>
    /// <returns>The matching JSON-path entry, or SND-WORKSHOP-011 when absent.</returns>
    public Result<JsonPathEntry> InspectJsonPath(HttpSurfaceExchange exchange, string jsonPath);

    /// <summary>Snapshot of the bounded recent exchanges kept by this runner.</summary>
    /// <returns>Recent exchanges, oldest first.</returns>
    public IReadOnlyList<HttpSurfaceExchange> SnapshotExchanges();
}

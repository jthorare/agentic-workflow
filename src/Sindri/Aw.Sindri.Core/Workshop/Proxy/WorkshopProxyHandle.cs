using System.Globalization;

namespace Aw.Sindri.Core.Workshop.Proxy;

/// <summary>Live handle to a started loopback workshop reverse proxy and its local PostHog stand-in.</summary>
/// <param name="endpoints">Bound loopback ports and per-run authentication token.</param>
/// <param name="trafficSnapshot">Reads the bounded scrubbed traffic log.</param>
/// <param name="postHogEventsSnapshot">Reads the scrubbed PostHog event names captured by the stand-in.</param>
/// <param name="lifetime">Owns both listeners and closes every active socket when disposed.</param>
public sealed class WorkshopProxyHandle(
    WorkshopProxyEndpoints endpoints,
    Func<IReadOnlyList<WorkshopTrafficEntry>> trafficSnapshot,
    Func<IReadOnlyList<string>> postHogEventsSnapshot,
    IAsyncDisposable lifetime) : IAsyncDisposable
{
    private readonly WorkshopProxyEndpoints _endpoints = endpoints ?? throw new ArgumentNullException(nameof(endpoints));
    private readonly Func<IReadOnlyList<WorkshopTrafficEntry>> _trafficSnapshot = trafficSnapshot ?? throw new ArgumentNullException(nameof(trafficSnapshot));
    private readonly Func<IReadOnlyList<string>> _postHogEventsSnapshot = postHogEventsSnapshot ?? throw new ArgumentNullException(nameof(postHogEventsSnapshot));
    private readonly IAsyncDisposable _lifetime = lifetime ?? throw new ArgumentNullException(nameof(lifetime));
    private int _disposed;

    /// <summary>Loopback front-door URL ('http://localhost:&lt;proxyPort&gt;').</summary>
    public string FrontDoorUrl { get; } = string.Create(CultureInfo.InvariantCulture, $"http://localhost:{(endpoints ?? throw new ArgumentNullException(nameof(endpoints))).ProxyPort}");

    /// <summary>Cookie bootstrap URL ('http://localhost:&lt;proxyPort&gt;/_sindri/bootstrap?token=&lt;token&gt;').</summary>
    public string BootstrapUrl { get; } = string.Create(CultureInfo.InvariantCulture, $"http://localhost:{endpoints.ProxyPort}/_sindri/bootstrap?token={endpoints.Token}");

    /// <summary>Per-run cryptographic hex token.</summary>
    public string Token => _endpoints.Token;

    /// <summary>Loopback URL of the local PostHog stand-in.</summary>
    public string PostHogUrl { get; } = string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{endpoints.PostHogPort}");

    /// <summary>Loopback port of the authenticated front-door reverse proxy.</summary>
    public int ProxyPort => _endpoints.ProxyPort;

    /// <summary>Loopback port of the local PostHog stand-in.</summary>
    public int PostHogPort => _endpoints.PostHogPort;

    /// <summary>Environment variables ('POSTHOG_HOST' and 'VITE_PUBLIC_POSTHOG_HOST') pointing at the stand-in.</summary>
    public IReadOnlyDictionary<string, string> PostHogEnvironment { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["POSTHOG_HOST"] = string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{endpoints.PostHogPort}"),
        ["VITE_PUBLIC_POSTHOG_HOST"] = string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{endpoints.PostHogPort}"),
    }.AsReadOnly();

    /// <summary>Returns the current bounded ring-buffer snapshot of scrubbed traffic entries, oldest first.</summary>
    /// <returns>The recorded traffic entries.</returns>
    public IReadOnlyList<WorkshopTrafficEntry> TrafficSnapshot() => _trafficSnapshot();

    /// <summary>Returns the scrubbed event names captured by the PostHog stand-in, oldest first.</summary>
    /// <returns>The captured event names.</returns>
    public IReadOnlyList<string> PostHogEventsSnapshot() => _postHogEventsSnapshot();

    /// <summary>Shuts down the proxy and PostHog stand-in listeners and closes every active socket.</summary>
    /// <returns>Completes when both servers have stopped.</returns>
    public ValueTask DisposeAsync() =>
        Interlocked.Exchange(ref _disposed, value: 1) == 0 ? _lifetime.DisposeAsync() : ValueTask.CompletedTask;
}

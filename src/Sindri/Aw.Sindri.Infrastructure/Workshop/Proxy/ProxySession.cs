using Aw.Sindri.Core.Workshop.Proxy;

namespace Aw.Sindri.Infrastructure.Workshop.Proxy;

internal sealed class ProxySession(ProxyServer proxy, LoopbackPostHogStandIn postHog) : IAsyncDisposable
{
    private readonly ProxyServer _proxy = proxy;
    private readonly LoopbackPostHogStandIn _postHog = postHog;

    internal int ProxyPort => _proxy.Port;

    internal int PostHogPort => _postHog.Port;

    internal IReadOnlyList<WorkshopTrafficEntry> TrafficSnapshot() => _proxy.TrafficSnapshot();

    internal IReadOnlyList<string> PostHogEventsSnapshot() => _postHog.EventsSnapshot();

    public async ValueTask DisposeAsync()
    {
        await _proxy.DisposeAsync().ConfigureAwait(false);
        await _postHog.DisposeAsync().ConfigureAwait(false);
    }
}

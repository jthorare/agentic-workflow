using Aw.Workshop.Core.Multiverse;
using Aw.Workshop.Core.Proxy;

namespace Aw.Workshop.Tests.Proxy;

/// <summary>Replays an action as a real POST through the proxy of each world, and reads the telemetry from that proxy's traffic.</summary>
internal sealed class HttpWorldDriver(HttpClient client, IReadOnlyDictionary<MultiverseWorldId, WorkshopProxyHandle> proxies) : IMultiverseWorldDriver
{
    internal const string Route = "POST /api/orders";

    public ValueTask<IReadOnlyList<DomElementCandidate>> InspectCandidatesAsync(MultiverseWorld world, CancellationToken cancellationToken) =>
        ValueTask.FromResult<IReadOnlyList<DomElementCandidate>>([new DomElementCandidate("order", TestId: SemanticTestId.From("place-order"))]);

    public async ValueTask<WorldTelemetrySnapshot> ReplayActionAsync(MultiverseWorld world, MultiverseAction action, DomElementCandidate matched, CancellationToken cancellationToken)
    {
        var proxy = proxies[world.Id];
        using var request = Order(proxy);
        using var response = await client.SendAsync(request, cancellationToken);
        _ = await response.Content.ReadAsStringAsync(cancellationToken);
        return new WorldTelemetrySnapshot(
            OrderCount: response.IsSuccessStatusCode ? 1 : 0,
            RouteCounts: new Dictionary<string, int>(StringComparer.Ordinal) { [Route] = 1 },
            RouteStatuses: new Dictionary<string, int>(StringComparer.Ordinal) { [Route] = (int)response.StatusCode });
    }

    internal static HttpRequestMessage Order(WorkshopProxyHandle proxy)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"{proxy.FrontDoorUrl}/api/orders")) { Content = new StringContent("order") };
        request.Headers.Add("Cookie", $"__sindri_workshop={proxy.Token}");
        return request;
    }
}

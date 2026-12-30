using System.Net;
using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Workshop.Chaos;
using Aw.Sindri.Infrastructure.Workshop.Chaos;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Infrastructure chaos HTTP proxy handler: Drop, Duplicate, HoldUntil release, D5 refusal, and Uncovered header.</summary>
[Lane(TestLane.Unit)]
public sealed class ChaosProxyHandlerTests
{
    private static readonly TrustPolicy _policy = new(["localhost:5173"], ["preview.example.test"]);

    [Fact]
    public async Task Duplicate_rule_on_owned_origin_delivers_payload_multiple_times_upstream()
    {
        var engine = new ChaosScheduleEngine(new FakeTimeProvider(), _policy);
        Assert.True(engine.AddRule(
            new ChaosRule(ChaosRuleId.From("r-dup"), "/api/orders", "POST", ChaosAction.Duplicate, DuplicateCount: 2),
            UrlTrustTier.Owned).IsSuccess);

        var stub = new CountingHandler();
        using var client = new HttpClient(new ChaosProxyHandler(engine, stub));
        using var request = new HttpRequestMessage(HttpMethod.Post, "http://localhost:5173/api/orders")
        {
            Content = new StringContent("{\"item\":\"widget\"}", Encoding.UTF8, "application/json"),
        };

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, stub.Bodies.Count);
        Assert.All(stub.Bodies, static b => Assert.Equal("{\"item\":\"widget\"}", b));
        Assert.Equal("duplicated", response.Headers.GetValues(ChaosProxyHandler.ChaosHeader).Single());
        Assert.Equal("covered", response.Headers.GetValues(ChaosProxyHandler.CoverageHeader).Single());
    }

    [Fact]
    public async Task Drop_and_d5_refusal_never_forward_to_upstream_and_tag_uncovered_foreign_traffic()
    {
        var engine = new ChaosScheduleEngine(new FakeTimeProvider(), _policy);
        Assert.True(engine.AddRule(
            new ChaosRule(ChaosRuleId.From("r-dup"), "/api/orders", "POST", ChaosAction.Duplicate, DuplicateCount: 2),
            UrlTrustTier.Owned).IsSuccess);

        var stub = new CountingHandler();
        using var client = new HttpClient(new ChaosProxyHandler(engine, stub));

        using var refused = await client.PostAsync("https://external.example.test/api/orders", new StringContent("{}"), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("refused", refused.Headers.GetValues(ChaosProxyHandler.ChaosHeader).Single());
        Assert.Equal("uncovered", refused.Headers.GetValues(ChaosProxyHandler.CoverageHeader).Single());
        Assert.Empty(stub.Bodies);

        engine.ClearRules();
        Assert.True(engine.AddRule(
            new ChaosRule(ChaosRuleId.From("r-drop"), "/api/items", "GET", ChaosAction.Drop),
            UrlTrustTier.Owned).IsSuccess);

        using var dropped = await client.GetAsync("http://localhost:5173/api/items", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, dropped.StatusCode);
        Assert.Equal("dropped", dropped.Headers.GetValues(ChaosProxyHandler.ChaosHeader).Single());
        Assert.Empty(stub.Bodies);
    }

    [Fact]
    public async Task HoldUntil_parks_http_request_until_barrier_releases()
    {
        var engine = new ChaosScheduleEngine(new FakeTimeProvider(), _policy);
        var barrier = ChaosBarrierId.From("b-http");
        Assert.True(engine.AddRule(
            new ChaosRule(ChaosRuleId.From("r-hold"), "/api/orders", "POST", ChaosAction.HoldUntil, BarrierId: barrier),
            UrlTrustTier.Owned).IsSuccess);

        var stub = new CountingHandler();
        using var client = new HttpClient(new ChaosProxyHandler(engine, stub));
        var pending = client.PostAsync("http://localhost:5173/api/orders", new StringContent("1"), TestContext.Current.CancellationToken);

        Assert.False(pending.IsCompleted);
        Assert.Equal(1, engine.HeldCount);
        Assert.Empty(stub.Bodies);

        Assert.Equal(1, engine.Release(barrier));
        using var response = await pending;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        _ = Assert.Single(stub.Bodies);
        Assert.Equal("held-and-released", response.Headers.GetValues(ChaosProxyHandler.ChaosHeader).Single());
    }

    private sealed class CountingHandler : HttpMessageHandler
    {
        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Bodies.Add(body);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("ok") };
        }
    }
}

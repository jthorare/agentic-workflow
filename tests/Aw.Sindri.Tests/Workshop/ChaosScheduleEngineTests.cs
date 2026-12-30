using System.Text;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Workshop.Chaos;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Time Strip chaos scheduler, D5 URL trust guard, Uncovered tagging, bounded barrier queue, and cancellation.</summary>
[Lane(TestLane.Unit)]
public sealed class ChaosScheduleEngineTests
{
    private static readonly TrustPolicy _policy = new(["localhost:5173", "127.0.0.1:5173"], ["preview.example.test"]);

    [Theory]
    [InlineData("http://localhost:5173/api/orders", UrlTrustTier.Owned)]
    [InlineData("http://127.0.0.1:5173/api/orders", UrlTrustTier.Owned)]
    [InlineData("https://preview.example.test/api/orders", UrlTrustTier.Preview)]
    [InlineData("https://external.example.test/api/orders", UrlTrustTier.Foreign)]
    [InlineData("not-a-url", UrlTrustTier.Foreign)]
    public void Trust_policy_classifies_origins_and_defaults_to_foreign(string rawUrl, UrlTrustTier expected) =>
        Assert.Equal(expected, _policy.Classify(rawUrl));

    [Theory]
    [InlineData(UrlTrustTier.Foreign, "POST", ChaosAction.Duplicate)]
    [InlineData(UrlTrustTier.Preview, "POST", ChaosAction.Duplicate)]
    [InlineData(UrlTrustTier.Foreign, "PUT", ChaosAction.Delay)]
    [InlineData(UrlTrustTier.Preview, "DELETE", ChaosAction.Drop)]
    [InlineData(UrlTrustTier.Foreign, "*", ChaosAction.Delay)]
    [InlineData(UrlTrustTier.Preview, "GET", ChaosAction.Duplicate)]
    [InlineData(UrlTrustTier.Foreign, "WSS", ChaosAction.Delay)]
    [InlineData(UrlTrustTier.Preview, "MKCOL", ChaosAction.Drop)]
    [InlineData(UrlTrustTier.Foreign, "PURGE", ChaosAction.Delay)]
    [InlineData(UrlTrustTier.Preview, "MOVE", ChaosAction.Drop)]
    [InlineData(UrlTrustTier.Foreign, "CONNECT", ChaosAction.Delay)]
    public void D5_guard_refuses_write_or_mutation_chaos_rules_on_foreign_and_preview(
        UrlTrustTier tier,
        string method,
        ChaosAction action)
    {
        var engine = new ChaosScheduleEngine(new FakeTimeProvider(), _policy);
        var rule = new ChaosRule(ChaosRuleId.From("r-1"), "/api/orders", method, action, DelayMs: 100);

        var result = engine.AddRule(rule, tier);

        Assert.True(result.IsError);
        Assert.Equal(ChaosErrors.TrustRefused.Code, result.Error.Code);
        Assert.Empty(engine.ListRules());
    }

    [Theory]
    [InlineData(UrlTrustTier.Foreign, "GET")]
    [InlineData(UrlTrustTier.Preview, "GET")]
    [InlineData(UrlTrustTier.Foreign, "HEAD")]
    [InlineData(UrlTrustTier.Preview, "OPTIONS")]
    public void D5_guard_allows_read_only_delay_and_drop_on_foreign_and_preview(UrlTrustTier tier, string method)
    {
        var engine = new ChaosScheduleEngine(new FakeTimeProvider(), _policy);
        var rule = new ChaosRule(ChaosRuleId.From("r-get"), "/api/items", method, ChaosAction.Delay, DelayMs: 50);

        var result = engine.AddRule(rule, tier);

        Assert.True(result.IsSuccess);
        _ = Assert.Single(engine.ListRules());
    }

    [Fact]
    public void Guard_caps_duplicate_count_rejects_uninitialized_ids_and_null_guards_matches()
    {
        var engine = new ChaosScheduleEngine(new FakeTimeProvider(), _policy);

        var tooMany = engine.AddRule(
            new ChaosRule(ChaosRuleId.From("r-cap"), "/api/orders", "POST", ChaosAction.Duplicate, DuplicateCount: 17),
            UrlTrustTier.Owned);
        Assert.True(tooMany.IsError);
        Assert.Equal(ChaosErrors.InvalidRule.Code, tooMany.Error.Code);

        var validNullMatch = new ChaosRule(ChaosRuleId.From("r-any"), string.Empty, string.Empty, ChaosAction.Drop);
        Assert.True(validNullMatch.Matches("GET", "/api/items"));
    }

    [Fact]
    public void D5_guard_allows_duplicate_write_rules_on_owned_origins()
    {
        var engine = new ChaosScheduleEngine(new FakeTimeProvider(), _policy);
        var rule = new ChaosRule(ChaosRuleId.From("r-dup"), "/api/orders", "POST", ChaosAction.Duplicate, DuplicateCount: 3);

        var result = engine.AddRule(rule, UrlTrustTier.Owned);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void Resources_bypassing_proxy_or_targeting_foreign_origins_are_tagged_uncovered()
    {
        var ownedCovered = ChaosTrustGuard.TagResource(new Uri("http://localhost:5173/app"), _policy, routedThroughProxy: true);
        var ownedBypassed = ChaosTrustGuard.TagResource(new Uri("http://localhost:5173/app"), _policy, routedThroughProxy: false);
        var foreignProxied = ChaosTrustGuard.TagResource(new Uri("https://external.example.test/api"), _policy, routedThroughProxy: true);

        Assert.Equal((UrlTrustTier.Owned, ResourceCoverage.Covered), (ownedCovered.Tier, ownedCovered.Coverage));
        Assert.Equal((UrlTrustTier.Owned, ResourceCoverage.Uncovered), (ownedBypassed.Tier, ownedBypassed.Coverage));
        Assert.Equal((UrlTrustTier.Foreign, ResourceCoverage.Uncovered), (foreignProxied.Tier, foreignProxied.Coverage));
    }

    [Fact]
    public async Task HoldUntil_enforces_bounded_queue_and_releases_by_barrier_id()
    {
        var clock = new FakeTimeProvider();
        var engine = new ChaosScheduleEngine(clock, _policy, maxQueueDepth: 2);
        var barrier = ChaosBarrierId.From("checkout-b1");
        Assert.True(engine.AddRule(
            new ChaosRule(ChaosRuleId.From("r-hold"), "/api/orders", "POST", ChaosAction.HoldUntil, BarrierId: barrier),
            UrlTrustTier.Owned).IsSuccess);

        var req = new ChaosRequest("POST", "/api/orders", new Uri("http://localhost:5173/api/orders"));
        var first = engine.EvaluateAsync(req, TestContext.Current.CancellationToken).AsTask();
        var second = engine.EvaluateAsync(req, TestContext.Current.CancellationToken).AsTask();
        Assert.Equal(2, engine.HeldCount);

        var third = await engine.EvaluateAsync(req, TestContext.Current.CancellationToken);
        Assert.Equal(ChaosDisposition.QueueFull, third.Disposition);
        Assert.Equal(0, third.DeliveryCount);

        Assert.Equal(0, engine.Release(ChaosBarrierId.From("other-barrier")));
        Assert.Equal(2, engine.HeldCount);

        Assert.Equal(2, engine.Release(barrier));
        Assert.Equal(0, engine.HeldCount);

        var outcomes = await Task.WhenAll(first, second);
        Assert.All(outcomes, static o => Assert.Equal(ChaosDisposition.HeldAndReleased, o.Disposition));
    }

    [Fact]
    public async Task Cancelling_a_held_request_removes_its_waiter_cleanly_from_the_bounded_queue()
    {
        var engine = new ChaosScheduleEngine(new FakeTimeProvider(), _policy, maxQueueDepth: 1);
        var barrier = ChaosBarrierId.From("b-cancel");
        Assert.True(engine.AddRule(
            new ChaosRule(ChaosRuleId.From("r-hold"), "/api/orders", "POST", ChaosAction.HoldUntil, BarrierId: barrier),
            UrlTrustTier.Owned).IsSuccess);

        using var cts = new CancellationTokenSource();
        var req = new ChaosRequest("POST", "/api/orders", new Uri("http://localhost:5173/api/orders"));
        var held = engine.EvaluateAsync(req, cts.Token).AsTask();
        Assert.Equal(1, engine.HeldCount);

        await cts.CancelAsync();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => held);
        Assert.Equal(0, engine.HeldCount);

        // Slot is free again after clean cancellation.
        var next = engine.EvaluateAsync(req, TestContext.Current.CancellationToken).AsTask();
        Assert.Equal(1, engine.HeldCount);
        Assert.Equal(1, engine.Release(barrier));
        Assert.Equal(ChaosDisposition.HeldAndReleased, (await next).Disposition);
    }

    [Fact]
    public async Task Delay_uses_injected_time_provider_deterministically()
    {
        var clock = new FakeTimeProvider();
        var engine = new ChaosScheduleEngine(clock, _policy);
        Assert.True(engine.AddRule(
            new ChaosRule(ChaosRuleId.From("r-delay"), "/api/orders", "POST", ChaosAction.Delay, DelayMs: 250),
            UrlTrustTier.Owned).IsSuccess);

        var task = engine.EvaluateAsync(
            new ChaosRequest("POST", "/api/orders", new Uri("http://localhost:5173/api/orders")),
            TestContext.Current.CancellationToken).AsTask();

        Assert.False(task.IsCompleted);
        clock.Advance(TimeSpan.FromMilliseconds(250));

        var outcome = await task;
        Assert.Equal(ChaosDisposition.Delayed, outcome.Disposition);
        Assert.Equal(250, outcome.AppliedDelayMs);
    }

    [Fact]
    public async Task Drop_and_runtime_trust_refusal_report_zero_deliveries()
    {
        var engine = new ChaosScheduleEngine(new FakeTimeProvider(), _policy);
        Assert.True(engine.AddRule(
            new ChaosRule(ChaosRuleId.From("r-dup"), "/api/orders", "POST", ChaosAction.Duplicate, DuplicateCount: 2),
            UrlTrustTier.Owned).IsSuccess);

        var foreignOutcome = await engine.EvaluateAsync(
            new ChaosRequest("POST", "/api/orders", new Uri("https://external.example.test/api/orders")),
            TestContext.Current.CancellationToken);

        Assert.Equal(ChaosDisposition.Refused, foreignOutcome.Disposition);
        Assert.Equal(0, foreignOutcome.DeliveryCount);
        Assert.Equal(ResourceCoverage.Uncovered, foreignOutcome.Coverage);

        engine.ClearRules();
        Assert.True(engine.AddRule(
            new ChaosRule(ChaosRuleId.From("r-drop"), "/api/items", "GET", ChaosAction.Drop),
            UrlTrustTier.Foreign).IsSuccess);

        var dropOutcome = await engine.EvaluateAsync(
            new ChaosRequest("GET", "/api/items", new Uri("http://localhost:5173/api/items")),
            TestContext.Current.CancellationToken);
        Assert.Equal(ChaosDisposition.Dropped, dropOutcome.Disposition);
        Assert.Equal(0, dropOutcome.DeliveryCount);
    }

    [Fact]
    public void Chaos_typed_ids_round_trip_through_json_and_reject_invalid_values()
    {
        var ruleId = ChaosRuleId.From("rule-order-1");
        var barrierId = ChaosBarrierId.From("barrier-checkout");
        var options = AwJson.CreateOptions(ChaosMultiverseJsonContext.Default);

        var ruleBytes = AwJson.Serialize(ruleId, options);
        var barrierBytes = AwJson.Serialize(barrierId, options);

        Assert.Equal("\"rule-order-1\"", Encoding.UTF8.GetString(ruleBytes));
        Assert.Equal("\"barrier-checkout\"", Encoding.UTF8.GetString(barrierBytes));
        Assert.Equal(ruleId, AwJson.Deserialize<ChaosRuleId>(ruleBytes, options).Value);
        Assert.Equal(barrierId, AwJson.Deserialize<ChaosBarrierId>(barrierBytes, options).Value);
        Assert.False(ChaosRuleId.TryFrom("has space", out _));
        Assert.False(ChaosBarrierId.TryFrom(string.Empty, out _));
    }
}

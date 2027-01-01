using System.Globalization;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Workshop.Chaos;
using Aw.Sindri.Core.Workshop.Multiverse;
using Aw.Sindri.Infrastructure.Workshop.Chaos;
using Aw.Sindri.Infrastructure.Workshop.Multiverse;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Multiverse 2–3 branch session, Master Driver switching, ranked semantic matching, safe pause, and divergence comparison.</summary>
[Lane(TestLane.Unit)]
public sealed class MultiverseSessionTests
{
    private static readonly MultiverseWorldId _baseId = MultiverseWorldId.From("w-base");
    private static readonly MultiverseWorldId _fixId = MultiverseWorldId.From("w-fix");
    private static readonly MultiverseWorldId _altId = MultiverseWorldId.From("w-alt");

    private static List<MultiverseWorldSpec> ThreeWorlds() =>
    [
        new(_baseId, "main", "Base", new Uri("http://localhost:5171/")),
        new(_fixId, "fix/idempotent", "Fix", new Uri("http://localhost:5172/")),
        new(_altId, "exp/batch", "Alt", new Uri("http://localhost:5173/")),
    ];

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void Session_enforces_2_to_3_branch_worlds(int count)
    {
        List<MultiverseWorldSpec> specs =
        [
            .. Enumerable.Range(1, count)
                .Select(i => new MultiverseWorldSpec(
                    MultiverseWorldId.From(string.Create(CultureInfo.InvariantCulture, $"w-{i}")),
                    string.Create(CultureInfo.InvariantCulture, $"branch-{i}"),
                    string.Create(CultureInfo.InvariantCulture, $"W{i}"),
                    new Uri(string.Create(CultureInfo.InvariantCulture, $"http://localhost:{5170 + i}/")))),
        ];

        var created = MultiverseSession.Create(specs);

        Assert.True(created.IsError);
        Assert.Equal(MultiverseErrors.InvalidWorldCount.Code, created.Error.Code);
    }

    [Fact]
    public void Semantic_target_matcher_ranks_testId_over_aria_over_appKey_over_css_and_skips_hidden()
    {
        var hiddenTestId = new DomElementCandidate("hidden", TestId: SemanticTestId.From("submit-btn"), IsVisible: false);
        var byCss = new DomElementCandidate("css-el", CssSelector: "button.submit");
        var byAppKey = new DomElementCandidate("key-el", AppKey: "checkout.submit", CssSelector: "button.submit");
        var byAria = new DomElementCandidate("aria-el", AriaRole: "button", AriaName: "Submit Order", AppKey: "checkout.submit", CssSelector: "button.submit");
        var byTestId = new DomElementCandidate("testid-el", TestId: SemanticTestId.From("submit-btn"), AriaRole: "button", AriaName: "Submit Order");

        var target = new SemanticTarget(
            TestId: SemanticTestId.From("submit-btn"),
            AriaRole: "button",
            AriaName: "submit order",
            AppKey: "checkout.submit",
            CssSelector: "button.submit");

        var r1 = SemanticTargetMatcher.Match(target, [hiddenTestId, byCss, byAppKey, byAria, byTestId]);
        Assert.Equal((true, SemanticMatchRank.TestId, "testid-el"), (r1.Matched, r1.Rank, r1.Candidate?.ElementKey));

        var r2 = SemanticTargetMatcher.Match(target, [hiddenTestId, byCss, byAppKey, byAria]);
        Assert.Equal((true, SemanticMatchRank.AriaRoleAndName, "aria-el"), (r2.Matched, r2.Rank, r2.Candidate?.ElementKey));

        var r3 = SemanticTargetMatcher.Match(target, [hiddenTestId, byCss, byAppKey]);
        Assert.Equal((true, SemanticMatchRank.AppKey, "key-el"), (r3.Matched, r3.Rank, r3.Candidate?.ElementKey));

        var r4 = SemanticTargetMatcher.Match(target, [hiddenTestId, byCss]);
        Assert.Equal((true, SemanticMatchRank.CssSelector, "css-el"), (r4.Matched, r4.Rank, r4.Candidate?.ElementKey));

        var empty = SemanticTargetMatcher.Match(new SemanticTarget(), [byTestId]);
        Assert.False(empty.Matched);
        Assert.Equal(SemanticMatchRank.None, empty.Rank);
    }

    [Fact]
    public async Task Missing_target_in_any_world_enters_safe_pause_without_dispatching_blind_clicks()
    {
        var session = MultiverseSession.Create(ThreeWorlds()).Value;
        var driver = new ScriptedMultiverseWorldDriver();
        var button = new DomElementCandidate("btn-1", TestId: SemanticTestId.From("place-order"));
        driver.SetCandidates(_baseId, [button]);
        driver.SetCandidates(_fixId, []);
        driver.SetCandidates(_altId, [button]);

        var action = new MultiverseAction("click", new SemanticTarget(TestId: SemanticTestId.From("place-order")));
        var result = await session.ReplayAsync(action, driver, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.Dispatched);
        Assert.True(result.Value.PausedForMissingTarget);
        Assert.Empty(driver.Dispatched);
        Assert.True(session.PauseState.IsPaused);
        Assert.Equal(_fixId, session.PauseState.WorldId);
        Assert.Equal("fix/idempotent", session.PauseState.Branch);
        Assert.Equal("testId=place-order", session.PauseState.MissingAnchor);

        var blocked = await session.ReplayAsync(action, driver, TestContext.Current.CancellationToken);
        Assert.True(blocked.IsError);
        Assert.Equal(MultiverseErrors.SessionPaused.Code, blocked.Error.Code);

        session.Resume();
        Assert.False(session.PauseState.IsPaused);
    }

    [Fact]
    public async Task Replay_computes_world_divergence_and_switching_master_recomputes_perspective()
    {
        var session = MultiverseSession.Create([.. ThreeWorlds().Take(2)]).Value;
        var zoom = session.ConfigureViewport(1200.0);
        Assert.InRange(zoom, 0.25, 1.0);

        var driver = new ScriptedMultiverseWorldDriver();
        var btn = new DomElementCandidate("order-btn", TestId: SemanticTestId.From("place-order"));
        driver.SetCandidates(_baseId, [btn]);
        driver.SetCandidates(_fixId, [btn]);
        driver.SetReplayHandler(_baseId, static (_, _) => new WorldTelemetrySnapshot(
            OrderCount: 2,
            RouteCounts: new Dictionary<string, int>(StringComparer.Ordinal) { ["POST /api/orders"] = 2 },
            RouteStatuses: new Dictionary<string, int>(StringComparer.Ordinal) { ["POST /api/orders"] = 201 },
            RenderedText: "2 orders created",
            DurationMs: 180.0));
        driver.SetReplayHandler(_fixId, static (_, _) => new WorldTelemetrySnapshot(
            OrderCount: 1,
            RouteCounts: new Dictionary<string, int>(StringComparer.Ordinal) { ["POST /api/orders"] = 1 },
            RouteStatuses: new Dictionary<string, int>(StringComparer.Ordinal) { ["POST /api/orders"] = 201 },
            RenderedText: "1 order created",
            DurationMs: 120.0));

        var action = new MultiverseAction("click", new SemanticTarget(TestId: SemanticTestId.From("place-order")));
        var outcome = (await session.ReplayAsync(action, driver, TestContext.Current.CancellationToken)).Value;

        Assert.True(outcome.Dispatched);
        Assert.Equal(2, driver.Dispatched.Count);
        var divFromBase = Assert.Single(outcome.Divergences);
        Assert.True(divFromBase.Diverged);
        Assert.Equal(_fixId, divFromBase.WorldId);
        Assert.Equal("1 order vs 2 orders", divFromBase.Headline);
        Assert.Equal(-60.0, divFromBase.TimingDeltaMs);

        Assert.True(session.SwitchMaster(_fixId).IsSuccess);
        Assert.Equal(_fixId, session.MasterWorldId);
        var divFromFix = Assert.Single(session.Divergences);
        Assert.Equal(_baseId, divFromFix.WorldId);
        Assert.Equal("2 orders vs 1 order", divFromFix.Headline);
        Assert.Equal(60.0, divFromFix.TimingDeltaMs);
    }

    [Fact]
    public async Task Replay_coordinator_aligns_shared_chaos_barrier_across_three_worlds()
    {
        var session = MultiverseSession.Create(ThreeWorlds()).Value;
        var driver = new ScriptedMultiverseWorldDriver();
        var policy = new TrustPolicy(["localhost:5171", "localhost:5172", "localhost:5173"], []);
        var chaos = new ChaosScheduleEngine(new FakeTimeProvider(), policy);
        var coordinator = new MultiverseReplayCoordinator(session, driver, chaos);

        var barrier = ChaosBarrierId.From("mv-order-sync");
        Assert.True(coordinator.AddSharedRule(
            new ChaosRule(ChaosRuleId.From("r-mv"), "/api/orders", "POST", ChaosAction.HoldUntil, BarrierId: barrier),
            UrlTrustTier.Owned).IsSuccess);

        var w1 = coordinator.EvaluateWorldRequestAsync(_baseId, "POST", "/api/orders", TestContext.Current.CancellationToken).AsTask();
        var w2 = coordinator.EvaluateWorldRequestAsync(_fixId, "POST", "/api/orders", TestContext.Current.CancellationToken).AsTask();
        var w3 = coordinator.EvaluateWorldRequestAsync(_altId, "POST", "/api/orders", TestContext.Current.CancellationToken).AsTask();

        Assert.Equal(3, chaos.HeldCount);
        Assert.Equal(3, coordinator.ReleaseBarrier(barrier));

        var results = await Task.WhenAll(w1, w2, w3);
        Assert.All(results, static r => Assert.Equal(ChaosDisposition.HeldAndReleased, r.Value.Disposition));
    }

    [Theory]
    [InlineData("http://localhost:5171/api/orders")]
    [InlineData("//localhost:5171/api/orders")]
    [InlineData("api/orders")]
    [InlineData("/\\localhost:5171/api/orders")]
    public async Task Coordinator_refuses_origin_override_paths_on_preview_or_foreign_worlds(string maliciousPath)
    {
        List<MultiverseWorldSpec> previewSpecs =
        [
            new(_baseId, "main", "Owned", new Uri("http://localhost:5171/")),
            new(_fixId, "preview", "Preview", new Uri("https://preview.example.test/")),
        ];
        var session = MultiverseSession.Create(previewSpecs).Value;
        var policy = new TrustPolicy(["localhost:5171"], ["preview.example.test"]);
        var chaos = new ChaosScheduleEngine(new FakeTimeProvider(), policy);
        Assert.True(chaos.AddRule(
            new ChaosRule(ChaosRuleId.From("r-dup"), "/api/orders", "POST", ChaosAction.Duplicate, DuplicateCount: 2),
            UrlTrustTier.Owned).IsSuccess);
        var coordinator = new MultiverseReplayCoordinator(session, new ScriptedMultiverseWorldDriver(), chaos);

        var blocked = await coordinator.EvaluateWorldRequestAsync(_fixId, "POST", maliciousPath, TestContext.Current.CancellationToken);
        Assert.True(blocked.IsError);
        Assert.Equal(ChaosErrors.TrustRefused.Code, blocked.Error.Code);

        var legitimate = await coordinator.EvaluateWorldRequestAsync(_fixId, "POST", "/api/orders", TestContext.Current.CancellationToken);
        Assert.True(legitimate.IsSuccess);
        Assert.Equal(ChaosDisposition.Refused, legitimate.Value.Disposition);
        Assert.Equal(UrlTrustTier.Preview, legitimate.Value.TrustTier);
    }

    [Fact]
    public void Workshop_chaos_and_multiverse_di_registrations_pass_validate_on_build()
    {
        var services = new ServiceCollection();
        _ = services.AddSingleton<TimeProvider>(new FakeTimeProvider());
        _ = services.AddWorkshopChaosInfrastructure();
        _ = services.AddWorkshopMultiverseInfrastructure();

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true,
        });
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IChaosScheduleEngine>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IMultiverseWorldDriver>());
    }

    [Fact]
    public void Divergence_surfaces_status_mismatch_and_session_guards_invalid_urls_and_viewport()
    {
        var badUrl = MultiverseSession.Create([
            new(_baseId, "main", "Base", new Uri("/relative", UriKind.Relative)),
            new(_fixId, "fix", "Fix", new Uri("http://localhost:5172/")),
        ]);
        Assert.True(badUrl.IsError);

        var session = MultiverseSession.Create([.. ThreeWorlds().Take(2)]).Value;
        Assert.Equal(0.5, session.ConfigureViewport(double.NaN));
        Assert.Equal(0.5, session.ConfigureViewport(-10.0));

        _ = session.RecordTelemetry(_baseId, new WorldTelemetrySnapshot(
            1,
            new Dictionary<string, int>(StringComparer.Ordinal) { ["POST /api/orders"] = 1 },
            new Dictionary<string, int>(StringComparer.Ordinal) { ["POST /api/orders"] = 200 }));
        var diffs = session.RecordTelemetry(_fixId, new WorldTelemetrySnapshot(
            1,
            new Dictionary<string, int>(StringComparer.Ordinal) { ["POST /api/orders"] = 1 },
            new Dictionary<string, int>(StringComparer.Ordinal) { ["POST /api/orders"] = 500 })).Value;

        var diff = Assert.Single(diffs);
        Assert.True(diff.Diverged);
        Assert.Equal("POST /api/orders: status 500 vs 200", diff.Headline);
    }

    [Fact]
    public void Multiverse_typed_ids_round_trip_through_json_and_reject_invalid_values()
    {
        var worldId = MultiverseWorldId.From("world-main");
        var testId = SemanticTestId.From("checkout-submit");
        var options = AwJson.CreateOptions(ChaosMultiverseJsonContext.Default);

        Assert.Equal(worldId, AwJson.Deserialize<MultiverseWorldId>(AwJson.Serialize(worldId, options), options).Value);
        Assert.Equal(testId, AwJson.Deserialize<SemanticTestId>(AwJson.Serialize(testId, options), options).Value);
        Assert.False(MultiverseWorldId.TryFrom("world with space", out _));
        Assert.False(SemanticTestId.TryFrom("   ", out _));
    }
}

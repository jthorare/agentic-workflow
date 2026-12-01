using System.Globalization;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Events;
using Aw.Meta.Features.Health;
using Aw.Meta.Testing;
using Aw.Meta.Tests.Reserve;

namespace Aw.Meta.Tests.Health;

// health shows how often the retry guard was overridden and the last three reasons, and never changes its attention verdict for it.
public sealed class ProblemOverrideHealthTests
{
    private readonly MetaWorld _world = new();
    private readonly InMemoryMetaEventStore _events = new();

    private async Task<HealthResponse> Health(bool withEvents = true)
    {
        var service = new HealthService(
            new HostProbe(_world.Processes, _world.Resources, new OomPolicyCheck(_world.Runner, _world.Paths), new ScriptStaleCheck(_world.Runner, _world.Paths), new BinaryStaleCheck(_world.Runner, new InMemoryInstalledBinaries(), new InMemoryBuildInfo(), _world.Values, _world.Paths), withEvents ? new OverrideCheck(_events) : null),
            new LaneCheck(_world.Config, new MissingLanes(_world.Sessions, _world.Messages, _world.Lanes), _world.LaneHealth, _world.Context),
            new OrphanKiller(_world.Processes, _world.Log, _world.Clock),
            _world.Values,
            _world.Config,
            Worlds.Advisor(_world),
            _world.Clock);
        var result = await service.Handle(new HealthRequest(KillOrphans: false), CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        return result.Value;
    }

    private async Task Overridden(string hash, string reason) =>
        _ = await _events.Append(MetaEvents.ProblemOverridden(_world.Clock.GetUtcNow(), "s-1", new OverrideFacts(hash, "unknown", reason, "2026-11-24T10:00:00Z")), CancellationToken.None);

    [Fact, Trait("Lane", "unit")]
    public async Task With_no_override_health_shows_none()
    {
        var health = await Health();

        Assert.Equal(0, health.ProblemOverrides);
        Assert.Null(health.ProblemOverrideReasons);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Health_counts_every_override_and_shows_the_last_three_reasons_oldest_first()
    {
        await Overridden("h1", "first");
        await Overridden("h2", "second");
        await Overridden("h3", "third");
        await Overridden("h4", "fourth");

        var health = await Health();

        Assert.Equal(4, health.ProblemOverrides);
        Assert.Equal(["second", "third", "fourth"], health.ProblemOverrideReasons);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Past_500_overrides_health_counts_and_shows_the_newest_ones()
    {
        for (var number = 1; number <= 501; number++)
        {
            var text = number.ToString(CultureInfo.InvariantCulture);
            await Overridden("h" + text, "reason " + text);
        }

        var health = await Health();

        Assert.Equal(500, health.ProblemOverrides);
        Assert.True(health.ProblemOverridesCapped);
        Assert.Equal(["reason 499", "reason 500", "reason 501"], health.ProblemOverrideReasons);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task With_exactly_500_overrides_the_count_is_whole_and_not_capped()
    {
        for (var number = 1; number <= 500; number++)
        {
            var text = number.ToString(CultureInfo.InvariantCulture);
            await Overridden("h" + text, "reason " + text);
        }

        var health = await Health();

        Assert.Equal(500, health.ProblemOverrides);
        Assert.False(health.ProblemOverridesCapped);
        Assert.Equal(["reason 498", "reason 499", "reason 500"], health.ProblemOverrideReasons);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Overrides_do_not_change_the_attention_verdict()
    {
        var quiet = await Health();
        await Overridden("h1", "polling");

        var overridden = await Health();

        Assert.Equal(quiet.Attention, overridden.Attention);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Without_an_event_log_health_shows_no_overrides()
    {
        await Overridden("h1", "polling");

        var health = await Health(withEvents: false);

        Assert.Equal(0, health.ProblemOverrides);
    }
}

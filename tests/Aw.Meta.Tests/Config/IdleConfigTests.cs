using Aw.Kernel.Json;
using Aw.Meta.Core;
using Aw.Meta.Core.Config;
using Aw.Meta.Host;
using Aw.Meta.Infrastructure.Config;
using Aw.Meta.Tests.Adapters;

namespace Aw.Meta.Tests.Config;

// #4913: each lane's allowed idle time, under "idle" in team.json.
public sealed class IdleConfigTests
{
    private static readonly TeamConfig _team = new("t1", "/work", ["meta", "api", "mac", "design"], "meta");

    [Fact, Trait("Lane", "unit")]
    public void A_team_without_the_block_gives_every_lane_twenty_minutes_and_escalates_after_two()
    {
        Assert.Equal(TimeSpan.FromMinutes(20), _team.Idle.Limit("api"));
        Assert.Equal(2, _team.Idle.EscalateAfter);
        Assert.False(_team.Idle.IsRemote("api"));
        Assert.Null(ThresholdChecks.Problem(_team));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_lane_limit_overrides_the_default_and_off_lets_the_lane_sit()
    {
        var idle = new IdleConfig("30m", new Dictionary<string, string>(StringComparer.Ordinal) { ["mac"] = "45m", ["design"] = IdleConfig.Off });

        Assert.Equal(TimeSpan.FromMinutes(30), idle.Limit("api"));
        Assert.Equal(TimeSpan.FromMinutes(45), idle.Limit("mac"));
        Assert.Equal(TimeSpan.FromMinutes(45), idle.Limit("MAC"));
        Assert.Null(idle.Limit("design"));
        Assert.Null(ThresholdChecks.Problem(_team with { Idle = idle }));
    }

    [Fact, Trait("Lane", "unit")]
    public void An_off_default_checks_only_the_lanes_given_a_limit()
    {
        var idle = new IdleConfig(IdleConfig.Off, new Dictionary<string, string>(StringComparer.Ordinal) { ["api"] = "1h" });

        Assert.Null(idle.Limit("mac"));
        Assert.Equal(TimeSpan.FromHours(1), idle.Limit("api"));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("soon", "idle.default")]
    [InlineData("0m", "idle.default")]
    [InlineData("-5m", "idle.default")]
    [InlineData("20x", "idle.default")]
    public void A_default_that_is_not_a_duration_or_off_is_refused(string value, string key)
    {
        var problem = ThresholdChecks.Problem(_team with { Idle = new IdleConfig(value) });

        Assert.NotNull(problem);
        Assert.Contains(key, problem, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_bad_lane_limit_an_unknown_lane_a_stranger_remote_and_a_zero_escalation_are_refused()
    {
        Assert.Contains("idle.lanes.mac", Problem(new IdleConfig(lanes: Lanes("mac", "Off"))), StringComparison.Ordinal);
        Assert.Contains("'qa', which is not a lane", Problem(new IdleConfig(lanes: Lanes("qa", "10m"))), StringComparison.Ordinal);
        Assert.Contains("idle.remote names 'qa'", Problem(new IdleConfig(remote: ["qa"])), StringComparison.Ordinal);
        Assert.Contains("idle.escalateAfter must be 1 or more, not 0", Problem(new IdleConfig(escalateAfter: 0)), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_keys_are_read_from_the_team_file_and_a_bad_value_is_AW_META_003_at_load()
    {
        using var dir = new TempDirectory();
        var path = Path.Combine(dir.Path, "team.json");
        var config = new FileMetaConfig(path, AwJson.CreateOptions(MetaJsonContext.Default));
        await File.WriteAllTextAsync(path, """{"team":"t1","repo":"/w","lanes":["meta","api","mac","design"],"idle":{"default":"20m","lanes":{"mac":"45m","design":"off"},"escalateAfter":3,"remote":["mac"]}}""", TestContext.Current.CancellationToken);

        var loaded = (await config.Load(CancellationToken.None)).Value;

        Assert.Equal(TimeSpan.FromMinutes(20), loaded.Idle.Limit("api"));
        Assert.Equal(TimeSpan.FromMinutes(45), loaded.Idle.Limit("mac"));
        Assert.Null(loaded.Idle.Limit("design"));
        Assert.Equal(3, loaded.Idle.EscalateAfter);
        Assert.True(loaded.Idle.IsRemote("mac"));

        await File.WriteAllTextAsync(path, """{"team":"t1","repo":"/w","lanes":["meta","api"],"idle":{"default":"soon"}}""", TestContext.Current.CancellationToken);

        var refused = await config.Load(CancellationToken.None);

        Assert.True(refused.IsError);
        Assert.Equal(MetaErrors.ConfigInvalid.Code, refused.Error.Code);
        Assert.Contains("idle.default", refused.Error.Message, StringComparison.Ordinal);
    }

    private static string? Problem(IdleConfig idle) => ThresholdChecks.Problem(_team with { Idle = idle });

    private static Dictionary<string, string> Lanes(string lane, string value) => new(StringComparer.Ordinal) { [lane] = value };
}

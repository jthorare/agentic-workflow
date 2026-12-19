using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Blocks;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>The 'schedule_once' block: it does the sum for one durable timer ('+10m', '+3h' or a UTC time) and fails a time that has passed.</summary>
[Lane(TestLane.Unit)]
public sealed class ScheduleOnceBlockTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<Result<BlockResult>> Run(JsonObject config) =>
        await new ScheduleOnceBlock(new FakeTimeProvider(_now)).Execute(BlockFakes.Context(config), Token);

    [Theory]
    [InlineData("+10m", 600)]
    [InlineData("+3h", 10800)]
    [InlineData("90s", 90)]
    public async Task A_delay_hands_on_the_seconds_to_sleep_and_when_the_timer_fires(string delay, int seconds)
    {
        var result = await Run(new JsonObject { ["delay"] = delay, ["label"] = "soak" });

        Assert.True(result.IsSuccess);
        Assert.Equal(seconds, result.Value.Outputs["waitedSeconds"]!.GetValue<double>());
        Assert.Equal(_now.AddSeconds(seconds).ToString("O", System.Globalization.CultureInfo.InvariantCulture), result.Value.Outputs["fireAt"]!.GetValue<string>());
        Assert.Equal("soak", result.Value.Outputs["label"]!.GetValue<string>());
        Assert.StartsWith("tmr_", result.Value.Outputs["timerId"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_at_time_in_UTC_sleeps_until_then_and_the_timer_id_is_the_same_on_a_replay()
    {
        var config = new JsonObject { ["at"] = "2026-12-18T15:00:00Z" };

        var first = await Run(config);
        var again = await Run(config);

        Assert.Equal(10800, first.Value.Outputs["waitedSeconds"]!.GetValue<double>());
        Assert.Equal(first.Value.Outputs["timerId"]!.GetValue<string>(), again.Value.Outputs["timerId"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("at", "2026-12-18T11:00:00Z")]
    [InlineData("at", "2026-12-18T15:00:00")]
    [InlineData("delay", "-5m")]
    [InlineData("delay", "soon")]
    public async Task A_time_that_has_passed_or_can_not_be_read_fails_the_node(string field, string value)
    {
        var result = await Run(new JsonObject { [field] = value });

        Assert.True(result.IsError);
    }

    [Fact]
    public void Config_check_wants_exactly_one_of_delay_and_at_in_the_names_the_block_uses()
    {
        var block = new ScheduleOnceBlock(new FakeTimeProvider(_now));

        var both = block.CheckConfig(new JsonObject { ["delay"] = "+1m", ["at"] = "2026-12-20T09:00:00Z" });
        var bad = block.CheckConfig(new JsonObject { ["delay"] = "soon" });

        Assert.Contains(both, static p => p.Problem.Contains("exactly one", StringComparison.Ordinal));
        Assert.Contains(bad, static p => p.Field == "delay");
        Assert.Empty(block.CheckConfig(new JsonObject { ["delay"] = "+10m" }));
    }
}

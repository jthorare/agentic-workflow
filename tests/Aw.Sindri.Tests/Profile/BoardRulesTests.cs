using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Infrastructure.Profile;

namespace Aw.Sindri.Tests.Profile;

/// <summary>The checks of the whole numbers in the profile's 'boards'.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardRulesTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(4)]
    public void No_limit_and_a_limit_above_zero_are_valid(int? limit) =>
        Assert.True(ProfileRules.Check(new SindriProfile(1, "thor", Boards: new BoardSettings { MaxConcurrentAgents = limit })).IsSuccess);

    [Fact]
    public void A_negative_limit_is_refused_with_its_key()
    {
        var refused = ProfileRules.Check(new SindriProfile(1, "thor", Boards: new BoardSettings { MaxConcurrentAgents = -1 }));

        Assert.Equal("SND-PROFILE-002", refused.Error.Code);
        Assert.Contains("boards.maxConcurrentAgents", refused.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_negative_number_is_refused_with_its_key()
    {
        (string Key, BoardSettings Boards)[] bad =
        [
            ("boards.maxOpenAgents", new BoardSettings { MaxOpenAgents = -1 }),
            ("boards.hostPressure.maxSwapOutMiB", new BoardSettings { HostPressure = new BoardHostPressureSettings(MaxSwapOutMiB: -1) }),
            ("boards.hostPressure.maxLoadPercent", new BoardSettings { HostPressure = new BoardHostPressureSettings(MaxLoadPercent: -1) }),
            ("boards.hostPressure.maxHeavyWaiting", new BoardSettings { HostPressure = new BoardHostPressureSettings(MaxHeavyWaiting: -1) }),
        ];

        Assert.All(bad, static b => Assert.Contains(b.Key + ":", ProfileRules.Check(new SindriProfile(1, "thor", Boards: b.Boards)).Error.Message, StringComparison.Ordinal));
    }

    [Fact]
    public void The_host_pressure_block_reads_from_yaml()
    {
        Assert.Null(YamlToJson.TryConvert("schemaVersion: 1\nuser: thor\nboards:\n  maxOpenAgents: 40\n  hostPressure:\n    maxLoadPercent: 150\n", out var json));

        var boards = AwJson.Deserialize<SindriProfile>(json, Host.SindriJson.CreateOptions()).Value.Boards!;

        Assert.Equal((40, new BoardHostPressureSettings(MaxLoadPercent: 150)), (boards.MaxOpenAgents!.Value, boards.HostPressure));
    }

    [Theory]
    [InlineData("4", 4)]
    [InlineData("four", null)]
    public void The_key_reads_a_whole_number_from_yaml(string value, int? limit)
    {
        Assert.Null(YamlToJson.TryConvert($"schemaVersion: 1\nuser: thor\nboards:\n  maxConcurrentAgents: {value}", out var json));

        var parsed = AwJson.Deserialize<SindriProfile>(json, Host.SindriJson.CreateOptions());

        Assert.Equal(limit, parsed.IsError ? null : parsed.Value.Boards?.MaxConcurrentAgents);
        Assert.Equal(limit is null, parsed.IsError);
    }
}

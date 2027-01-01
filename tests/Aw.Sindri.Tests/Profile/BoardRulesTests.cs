using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Infrastructure.Profile;

namespace Aw.Sindri.Tests.Profile;

/// <summary>The checks of the profile's 'boards.maxConcurrentAgents'.</summary>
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

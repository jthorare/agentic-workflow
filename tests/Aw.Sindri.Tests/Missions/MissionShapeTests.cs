using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Missions;

namespace Aw.Sindri.Tests.Missions;

/// <summary>The JSON names of the states and switches a mission keeps.</summary>
[Lane(TestLane.Unit)]
public sealed class MissionShapeTests
{
    [Fact]
    public void Each_state_and_switch_has_its_wire_name()
    {
        Assert.Equal("""["planning","to-approve","building","paused","replanning","closing-checks","done","cancelled"]""", Names<MissionState>());
        Assert.Equal("""["waiting","running","pr-open","proven","merged","held","failed"]""", Names<MissionStageState>());
        Assert.Equal("""["me","auto"]""", Names<CardMerge>());
    }

    [Fact]
    public void A_number_is_not_a_state_or_a_switch()
    {
        _ = Assert.Throws<JsonException>(static () => JsonSerializer.Deserialize<CardMerge>("1"));
        _ = Assert.Throws<JsonException>(static () => JsonSerializer.Deserialize<MissionState>("0"));
        _ = Assert.Throws<JsonException>(static () => JsonSerializer.Deserialize<MissionStageState>("0"));
    }

    private static string Names<TEnum>()
        where TEnum : struct, Enum =>
        "[" + string.Join(',', Enum.GetValues<TEnum>().Select(static value => JsonSerializer.Serialize(value))) + "]";
}

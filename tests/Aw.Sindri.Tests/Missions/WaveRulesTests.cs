using Aw.Kernel.Testing;
using Aw.Sindri.Core.Missions;

namespace Aw.Sindri.Tests.Missions;

[Lane(TestLane.Unit)]
public sealed class WaveRulesTests
{
    [Fact]
    public void Wave_numbers_follow_the_longest_chain()
    {
        var waves = WaveRules.Waves(
        [
            new("S1", []),
            new("S2", ["S1"]), new("S3", ["S1"]), new("S4", ["S1"]), new("S5", ["S1"]),
            new("S6", ["S2"]), new("S7", ["S3", "S1"]), new("S8", ["S4", "S5"]),
        ]);

        Assert.Equal([1, 2, 2, 2, 2, 3, 3, 3], Enumerable.Range(1, 8).Select(i => waves[$"S{i}"]));
    }

    [Fact]
    public void New_revision_reset_clears_merge_set_by()
    {
        var card = new Card("S2", CardMerge.Auto, "owner");

        Assert.Equal(new Card("S2"), card.Revised(stageChanged: true));
        Assert.Equal(card, card.Revised(stageChanged: false));
    }
}

using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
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
            Need("S1"),
            Need("S2", "S1"), Need("S3", "S1"), Need("S4", "S1"), Need("S5", "S1"),
            Need("S6", "S2"), Need("S7", "S3", "S1"), Need("S8", "S4", "S5"),
        ]);

        Assert.Equal([1, 2, 2, 2, 2, 3, 3, 3], Enumerable.Range(1, 8).Select(i => waves[StageId.From("S" + i.ToString(CultureInfo.InvariantCulture))]));
    }

    [Fact]
    public void New_revision_reset_clears_merge_set_by()
    {
        var card = new Card(StageId.From("S2"), CardMerge.Auto, "owner");

        Assert.Equal(new Card(StageId.From("S2")), card.Revised(stageChanged: true));
        Assert.Equal(card, card.Revised(stageChanged: false));
    }

    private static StageDeps Need(string id, params string[] deps) => new(StageId.From(id), [.. deps.Select(StageId.From)]);
}

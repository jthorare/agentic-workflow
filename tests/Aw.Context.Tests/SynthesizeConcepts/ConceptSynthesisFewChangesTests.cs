using System.Globalization;
using Aw.Context.Core.Engine;

namespace Aw.Context.Tests.SynthesizeConcepts;

/// <summary>A run with few changes compares only what changed with the other records, not every record with every other one, and finds what a run from nothing finds.</summary>
[Trait("Lane", "unit")]
public sealed class ConceptSynthesisFewChangesTests
{
    private const int Records = 60;

    // One group holds the whole circle: under the default cap it would be split into single records, and no group would be left to name.
    private static readonly ConceptSynthesisSettings _settings = new() { MaxGroup = 100 };

    private static string Key(int number) => string.Create(CultureInfo.InvariantCulture, $"linear:issue/ENG-{number:D3}");

    // Records 5.9 degrees apart around the circle, so each one has near neighbours and the nearest eight are never all of them.
    private static async Task<SynthesisRig> Finished()
    {
        var rig = new SynthesisRig();
        for (var i = 0; i < Records; i++)
        {
            await rig.Add("linear", Key(i), i * 5.9);
        }

        Assert.Equal(1, (await rig.Run(settings: _settings)).Labeled);
        return rig;
    }

    private static async Task<int> Compared(SynthesisRig rig)
    {
        var before = rig.Scan.Compared;
        var report = await rig.Run(settings: _settings);
        Assert.Null(report.Code);
        return rig.Scan.Compared - before;
    }

    [Fact]
    public async Task One_new_record_is_compared_with_the_others_and_no_other_pair_is_compared_again()
    {
        var rig = await Finished();
        await rig.Add("docs", "docs:doc/retry.md", 100);

        // its own scan over all 61, and one comparison for each of the 60 others
        Assert.Equal(Records + 1 + Records, await Compared(rig));
    }

    [Fact]
    public async Task A_new_version_with_the_same_vector_compares_nothing()
    {
        var rig = await Finished();
        _ = await rig.Write("linear", Key(3), "text of " + Key(3), version: "v2");

        Assert.Equal(0, await Compared(rig));
    }

    [Fact]
    public async Task Work_the_token_cap_left_is_finished_without_a_comparison()
    {
        var rig = await Finished();
        await rig.Add("docs", "docs:doc/retry.md", 100);
        Assert.True((await rig.Run(maxTokens: 1, _settings)).Queued > 0);

        Assert.Equal(0, await Compared(rig));
    }

    [Fact]
    public async Task A_removed_record_compares_again_only_the_records_it_was_near_to()
    {
        var rig = await Finished();
        await rig.Remove("linear", Key(30));

        // the four on each side had it among their nearest eight; two more for a tie at the edge of a list
        Assert.InRange(await Compared(rig), Records - 1, 10 * (Records - 1));
    }
}

using Aw.Kernel.Testing;
using Aw.Sindri.Core.Evolve;

namespace Aw.Sindri.Tests.Evolve;

/// <summary>
/// ConfirmedCorrectionOnly (issue 5222, plan position 09, TP-29): two independent confirmed fixes nominate one correction; a retry, a repeated comment,
/// a failed reply and an open finding add nothing; an accepted tradeoff or a false positive counts against it.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ConfirmedCorrectionOnlyTests
{
    [Fact]
    public void Two_confirmed_fixes_from_independent_lineages_nominate_one_correction()
    {
        var candidate = Assert.Single(CorrectionGroups.Group([Corrections.Fix(1, "aa01"), Corrections.Fix(2, "bb02", provider: "codex")]));

        Assert.Equal(CorrectionRoute.Nominate, candidate.Route);
        Assert.Equal(2, candidate.Support);
        Assert.Equal(0, candidate.Contradicting);
        Assert.Equal(["transcript:aa010000#1", "transcript:bb020000#2"], candidate.SourceRefs);
        Assert.Equal(["claude-code", "codex"], candidate.Providers);
    }

    [Fact]
    public void A_retry_and_a_repeated_comment_in_one_lineage_stay_one_support()
    {
        // why: the same observation twice is a retry; a second finding on the same lineage is a repeated comment, not an independent recurrence
        var outcomes = new[] { Corrections.Fix(1, "aa01"), Corrections.Fix(1, "aa01"), Corrections.Fix(2, "aa01", finding: "f2") };

        var candidate = Assert.Single(CorrectionGroups.Group(outcomes));

        Assert.Equal(1, candidate.Support);
        Assert.Equal(CorrectionRoute.Wait, candidate.Route);
    }

    [Fact]
    public void A_moved_merge_base_is_a_new_observation_but_the_same_lineage_still_counts_once()
    {
        var outcomes = new[] { Corrections.Fix(1, "aa01"), Corrections.Fix(2, "aa01", mergeBase: "bbbb0002") };

        Assert.Equal(1, Assert.Single(CorrectionGroups.Group(outcomes)).Support);
    }

    [Theory]
    [InlineData(nameof(CorrectionDisposition.FailedReply))]
    [InlineData(nameof(CorrectionDisposition.Unresolved))]
    public void A_failed_reply_or_an_open_finding_neither_supports_nor_contradicts(string name)
    {
        var disposition = Enum.Parse<CorrectionDisposition>(name);   // why: the enum is internal, and xUnit needs a public test signature
        var outcomes = new[] { Corrections.Of(1, disposition, "aa01"), Corrections.Of(2, disposition, "bb02"), Corrections.Of(3, disposition, "cc03") };

        var candidate = Assert.Single(CorrectionGroups.Group(outcomes));

        Assert.Equal(0, candidate.Support);
        Assert.Equal(0, candidate.Contradicting);
        Assert.Equal(CorrectionRoute.Wait, candidate.Route);
        Assert.Empty(candidate.SourceRefs);
    }

    [Fact]
    public void An_accepted_tradeoff_counts_against_and_sends_the_correction_to_private_inspection()
    {
        var outcomes = new[] { Corrections.Fix(1, "aa01"), Corrections.Fix(2, "bb02"), Corrections.Of(3, CorrectionDisposition.AcceptedTradeoff, "cc03") };

        var candidate = Assert.Single(CorrectionGroups.Group(outcomes));

        Assert.Equal(2, candidate.Support);
        Assert.Equal(1, candidate.Contradicting);
        Assert.Equal(CorrectionRoute.Inspect, candidate.Route);
    }

    [Fact]
    public void A_false_positive_on_the_same_correction_counts_against_it_and_sends_it_to_private_inspection()
    {
        var outcomes = new[]
        {
            Corrections.Fix(1, "aa01"),
            Corrections.Fix(2, "bb02"),
            Corrections.Of(3, CorrectionDisposition.FalsePositive, "cc03"),
            Corrections.Of(4, CorrectionDisposition.FalsePositive, "dd04"),
        };

        var candidate = Assert.Single(CorrectionGroups.Group(outcomes));

        Assert.Equal(2, candidate.Support);
        Assert.Equal(2, candidate.Contradicting);
        Assert.Equal(CorrectionRoute.Inspect, candidate.Route);
    }

    [Fact]
    public void Titles_that_differ_only_in_case_and_punctuation_group_together_and_other_titles_do_not()
    {
        var outcomes = new[]
        {
            Corrections.Fix(1, "aa01"),
            Corrections.Of(2, CorrectionDisposition.ConfirmedFix, "bb02", title: "run the tests, before saying DONE!"),
            Corrections.Of(3, CorrectionDisposition.ConfirmedFix, "cc03", title: "Keep the public API"),
        };

        var candidates = CorrectionGroups.Group(outcomes);

        Assert.Equal([("Keep the public API", 1), (Corrections.Title, 2)], candidates.Select(static c => (c.Title, c.Support)));
    }
}

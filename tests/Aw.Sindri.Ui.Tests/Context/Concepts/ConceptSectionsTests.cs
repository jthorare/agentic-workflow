using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Context.Concepts;

namespace Aw.Sindri.Ui.Tests.Context.Concepts;

/// <summary>The concept list splits into pinned, active, all by size and other (#2976); a concept shows once.</summary>
[Lane(TestLane.Unit)]
public sealed class ConceptSectionsTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private static ConceptSectionInput C(string name, int files = 10, int? daysAgo = null, bool pinned = false, bool other = false) =>
        new("concept:" + name, name, files, daysAgo is { } d ? _now.AddDays(-d) : null, pinned, other);

    private static string[] Names(IEnumerable<ConceptSectionInput> rows) => [.. rows.Select(r => r.Name)];

    [Fact]
    public void All_orders_by_files_descending_then_name()
    {
        var sections = ConceptSections.Split([C("b", 5), C("a", 5), C("big", 400), C("small", 3)], _now);

        Assert.Equal(["big", "a", "b", "small"], Names(sections.All));
    }

    [Fact]
    public void Pinned_shows_eight_and_counts_the_rest()
    {
        var pins = Enumerable.Range(1, 11).Select(i => C("p" + i, pinned: true)).ToList();

        var sections = ConceptSections.Split(pins, _now);

        Assert.Equal(["p1", "p2", "p3", "p4", "p5", "p6", "p7", "p8"], Names(sections.Pinned));
        Assert.Equal(3, sections.MorePinned);
    }

    [Fact]
    public void Pinned_has_no_more_count_at_the_cap()
    {
        var sections = ConceptSections.Split([.. Enumerable.Range(1, 8).Select(i => C("p" + i, pinned: true))], _now);

        Assert.Equal(0, sections.MorePinned);
    }

    [Fact]
    public void Active_holds_the_six_newest_within_14_days()
    {
        var concepts = Enumerable.Range(0, 9).Select(i => C("c" + i, daysAgo: i)).ToList();

        var sections = ConceptSections.Split(concepts, _now);

        Assert.Equal(["c0", "c1", "c2", "c3", "c4", "c5"], Names(sections.Active));
        Assert.Equal(["c6", "c7", "c8"], Names(sections.All.OrderBy(c => c.Name, StringComparer.Ordinal)));
    }

    [Fact]
    public void A_concept_changed_15_days_ago_is_not_active()
    {
        var sections = ConceptSections.Split([C("old", daysAgo: 15), C("edge", daysAgo: 14), C("undated")], _now);

        Assert.Equal(["edge"], Names(sections.Active));
        Assert.Equal(["old", "undated"], Names(sections.All.OrderBy(c => c.Name, StringComparer.Ordinal)));
    }

    [Fact]
    public void A_pinned_active_concept_shows_once_in_pinned()
    {
        var sections = ConceptSections.Split([C("hot", daysAgo: 1, pinned: true), C("warm", daysAgo: 2)], _now);

        Assert.Equal(["hot"], Names(sections.Pinned));
        Assert.Equal(["warm"], Names(sections.Active));
        Assert.Empty(sections.All);
    }

    [Fact]
    public void Other_stays_out_of_every_list_and_comes_last()
    {
        var sections = ConceptSections.Split([C("Other", files: 9000, daysAgo: 0, other: true), C("a", 5)], _now);

        Assert.Equal("Other", sections.Other?.Name);
        Assert.DoesNotContain(sections.All, c => c.IsOther);
        Assert.DoesNotContain(sections.Active, c => c.IsOther);
    }

    [Fact]
    public void No_other_row_leaves_other_null()
    {
        Assert.Null(ConceptSections.Split([C("a")], _now).Other);
    }
}

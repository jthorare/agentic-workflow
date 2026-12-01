using System.Globalization;
using Aw.Context.Core.Concepts;

namespace Aw.Context.Tests.Concepts;

[Trait("Lane", "unit")]
public sealed class ConceptOverlapTests
{
    private static readonly ConceptOverlapRules _rules = ConceptOverlapRules.Default;

    private static ConceptOverlapInput Concept(string key, string[] terms, string[]? files = null, bool pinned = false) =>
        new("concept:" + key, terms, files ?? [], pinned);

    private static string[] Files(string prefix, int count) => [.. Enumerable.Range(1, count).Select(i => string.Create(CultureInfo.InvariantCulture, $"{prefix}{i}.cs"))];

    [Fact]
    public void The_three_tab_concepts_overlap_on_three_of_five_terms()
    {
        var management = Concept("tab-management", ["tab", "groups", "group", "strip", "manage"]);
        var grouping = Concept("tab-grouping", ["tab", "groups", "group", "collapse", "expand"]);
        var pinning = Concept("tab-pinning", ["tab", "groups", "group", "pin", "restore"]);

        Assert.True(ConceptOverlap.Overlaps(management, grouping, _rules));
        Assert.True(ConceptOverlap.Overlaps(management, pinning, _rules));
        Assert.True(ConceptOverlap.Overlaps(grouping, pinning, _rules));
    }

    [Fact]
    public void Two_shared_terms_do_not_overlap_even_when_they_are_all_of_the_smaller_set()
    {
        var small = Concept("small", ["tab", "group"]);
        var large = Concept("large", ["tab", "group", "strip", "manage", "pin"]);

        Assert.False(ConceptOverlap.Overlaps(small, large, _rules));
    }

    [Fact]
    public void Three_shared_terms_below_sixty_percent_of_the_smaller_set_do_not_overlap()
    {
        var a = Concept("a", ["x", "y", "z", "a1", "a2", "a3"]);
        var b = Concept("b", ["x", "y", "z", "b1", "b2", "b3"]);

        Assert.False(ConceptOverlap.Overlaps(a, b, _rules));
    }

    [Fact]
    public void Half_of_the_smaller_file_set_overlaps_when_each_has_three_files()
    {
        var a = Concept("a", ["p"], [.. Files("shared", 2), .. Files("a", 2)]);
        var b = Concept("b", ["q"], [.. Files("shared", 2), .. Files("b", 2)]);

        Assert.True(ConceptOverlap.Overlaps(a, b, _rules));
    }

    [Fact]
    public void A_file_overlap_does_not_count_when_a_concept_has_fewer_than_three_files()
    {
        var a = Concept("a", ["p"], ["shared1.cs", "shared2.cs"]);
        var b = Concept("b", ["q"], [.. Files("shared", 2), .. Files("b", 2)]);

        Assert.False(ConceptOverlap.Overlaps(a, b, _rules));
    }

    [Fact]
    public void A_twin_folds_into_the_largest_concept()
    {
        var big = Concept("big", ["tab", "groups", "group", "strip", "manage"], Files("big", 10));
        var twin = Concept("twin", ["tab", "groups", "group", "collapse", "expand"], Files("twin", 3));
        var other = Concept("other-thing", ["billing", "invoice"], Files("bill", 4));

        var folds = ConceptOverlap.Fold([twin, other, big], _rules);

        var fold = Assert.Single(folds);
        Assert.Equal("concept:big", fold.Primary);
        Assert.Equal(["concept:twin"], fold.Twins);
    }

    [Fact]
    public void A_concept_that_overlaps_only_a_twin_stays_alone_with_no_chain()
    {
        // a~b and b~c, but a and c share nothing: c must not be dragged in through b.
        var a = Concept("a", ["t1", "t2", "t3", "t4", "t5"], Files("a", 9));
        var b = Concept("b", ["t1", "t2", "t3", "u4", "u5"], Files("b", 5));
        var c = Concept("c", ["u4", "u5", "v1"], Files("c", 3));
        var d = Concept("d", ["t3", "u4", "u5", "v2", "v3"], Files("d", 3));

        Assert.True(ConceptOverlap.Overlaps(b, d, _rules));
        Assert.False(ConceptOverlap.Overlaps(a, d, _rules));

        var folds = ConceptOverlap.Fold([a, b, c, d], _rules);

        var fold = Assert.Single(folds);
        Assert.Equal("concept:a", fold.Primary);
        Assert.Equal(["concept:b"], fold.Twins);
    }

    [Fact]
    public void A_pin_never_folds_and_never_takes_a_twin()
    {
        var pin = Concept("pin", ["tab", "groups", "group", "strip", "manage"], Files("pin", 2), pinned: true);
        var twin = Concept("twin", ["tab", "groups", "group", "collapse", "expand"], Files("twin", 8));
        var other = Concept("twin-two", ["tab", "groups", "group", "pin", "restore"], Files("two", 3));

        var folds = ConceptOverlap.Fold([pin, twin, other], _rules);

        var fold = Assert.Single(folds);
        Assert.Equal("concept:twin", fold.Primary);
        Assert.Equal(["concept:twin-two"], fold.Twins);
    }

    [Fact]
    public void Concepts_with_no_overlap_give_no_folds()
    {
        var folds = ConceptOverlap.Fold([Concept("a", ["x", "y"]), Concept("b", ["p", "q"])], _rules);

        Assert.Empty(folds);
    }
}

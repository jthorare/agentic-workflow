using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Core.Similarity;

namespace Aw.CodeIndex.Tests.Similarity;

[Trait("Lane", "unit")]
public sealed class DuplicateJudgeTests
{
    [Theory]
    [InlineData("Sum", "sum")]
    [InlineData("ParseHTTPHeader2", "parse-http-header2")]
    [InlineData("get_Total", "get-total")]
    [InlineData("<lambda>", "lambda")]
    [InlineData("__", "symbol")]
    public void Kebab_splits_words_and_lowers_them(string name, string expected)
        => Assert.Equal(expected, DuplicateJudge.Kebab(name));

    [Fact]
    public void A_repeated_slug_gets_a_number()
    {
        var taken = new HashSet<string>(StringComparer.Ordinal);

        Assert.Equal("dup-sum-matches-total", DuplicateJudge.Slug("Sum", "Total", taken));
        Assert.Equal("dup-sum-matches-total-2", DuplicateJudge.Slug("Sum", "Total", taken));
    }

    [Fact]
    public void Called_names_are_members_and_calls_but_not_keywords_or_the_own_name()
    {
        string[] tokens = ["int", "Sum", "(", "x", ")", "{", "if", "(", "x", ".", "Ready", ")", "return", "Math", ".", "Round", "(", "x", ")", ";", "}"];

        var names = DuplicateJudge.CalledNames(tokens, "Sum");

        Assert.Equal(["Ready", "Round"], names.Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact]
    public void Two_empty_name_sets_overlap_fully_and_disjoint_ones_not_at_all()
    {
        Assert.Equal(1.0, DuplicateJudge.Overlap(new HashSet<string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal)));
        Assert.Equal(0.0, DuplicateJudge.Overlap(new HashSet<string>(StringComparer.Ordinal) { "A" }, new HashSet<string>(StringComparer.Ordinal) { "B" }));
        Assert.Equal(0.5, DuplicateJudge.Overlap(new HashSet<string>(StringComparer.Ordinal) { "A", "B" }, new HashSet<string>(StringComparer.Ordinal) { "A" }));
    }

    [Theory]
    [InlineData(DuplicateKind.Logic, 1.0, 1.0, 80, DuplicateSeverity.Blocking)]
    [InlineData(DuplicateKind.Test, 1.0, 1.0, 80, DuplicateSeverity.Issue)]
    [InlineData(DuplicateKind.Logic, 1.0, 1.0, 40, DuplicateSeverity.Issue)]
    [InlineData(DuplicateKind.Logic, 0.92, 0.5, 80, DuplicateSeverity.Issue)]
    [InlineData(DuplicateKind.Logic, 0.82, 0.5, 80, DuplicateSeverity.Suggestion)]
    [InlineData(DuplicateKind.Test, 0.92, 0.5, 80, DuplicateSeverity.Suggestion)]
    public void Severity_grows_with_similarity_overlap_and_size(DuplicateKind kind, double similarity, double overlap, int tokens, DuplicateSeverity expected)
        => Assert.Equal(expected, DuplicateJudge.Severity(kind, similarity, overlap, tokens));

    [Fact]
    public void A_match_that_calls_other_things_is_no_duplicate()
        => Assert.Null(DuplicateJudge.Severity(DuplicateKind.Logic, 1.0, 0.2, 200));
}

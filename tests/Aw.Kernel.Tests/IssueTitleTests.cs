namespace Aw.Kernel.Tests;

/// <summary>The one rule for a title that starts with its issue's number.</summary>
public sealed class IssueTitleTests
{
    [Theory, Trait("Lane", "unit")]
    [InlineData("GH-42", "#42")]
    [InlineData("gh-42", "#42")]
    [InlineData("ABC-7", "ABC-7")]
    [InlineData("GH-", "GH-")]
    public void A_github_key_is_shown_as_its_number(string key, string tag) => Assert.Equal(tag, IssueTitle.Tag(key));

    [Theory, Trait("Lane", "unit")]
    [InlineData("GH-42: Fix the export", "", "Fix the export")]
    [InlineData("#42 Fix the export", "", "Fix the export")]
    [InlineData("[web] #42 - Fix the export", "[web] ", "Fix the export")]
    [InlineData("GH-42", "", "")]
    [InlineData("[web] #42", "[web] ", "")]
    public void A_title_that_starts_with_its_number_is_cut_around_it(string title, string lead, string rest) =>
        Assert.Equal((lead, rest), IssueTitle.Split(title, "GH-42"));

    [Theory, Trait("Lane", "unit")]
    [InlineData("Fix the export for GH-42")]
    [InlineData("#421 Fix the export")]
    [InlineData("")]
    public void A_title_that_does_not_start_with_its_number_is_not_cut(string title) => Assert.Null(IssueTitle.Split(title, "GH-42"));
}

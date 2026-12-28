using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.ReviewPage;

/// <summary>A pasted pull request link opens it (issue 2980).</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewQueryTests
{
    [Theory]
    [InlineData("https://github.com/acme/api/pull/2071", "acme/api", 2071)]
    [InlineData("  https://github.com/acme/api/pull/2071/files#diff-1 ", "acme/api", 2071)]
    [InlineData("acme/api#2071", "acme/api", 2071)]
    public void A_link_names_its_pull_request(string text, string repo, int number)
    {
        Assert.True(ReviewQuery.TryLink(text, out var found, out var at));
        Assert.Equal((repo, number), (found, at));
    }

    [Theory]
    [InlineData("retry")]
    [InlineData("repo:acme/api")]
    [InlineData("https://github.com/acme/api/issues/2071")]
    [InlineData("https://github.com/acme/api/pull/0")]
    public void Anything_else_is_a_search(string text) => Assert.False(ReviewQuery.TryLink(text, out _, out _));
}

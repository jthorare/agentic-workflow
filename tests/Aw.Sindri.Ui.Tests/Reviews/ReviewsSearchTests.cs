using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.Reviews;

/// <summary>The person's own searches beside the fixed entries (issue 2980), over the API's 'some' golden.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewsSearchTests
{
    private readonly ReviewsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string Refs(ReviewsPageViewModel page) => string.Join(' ', page.Repos.SelectMany(static r => r.Rows).Select(static r => r.Ref));

    [Fact]
    public async Task A_search_reads_both_entries_and_clearing_it_shows_the_picked_one_again()
    {
        var page = await _f.Shown(Token);
        var before = Refs(page);

        page.SearchText = "repo:acme/web";

        Assert.Equal("acme/web#880 acme/web#875", Refs(page));
        Assert.All(page.Boards, static b => Assert.False(b.IsSelected));

        page.SearchText = string.Empty;

        Assert.Equal(before, Refs(page));
    }

    [Fact]
    public async Task A_search_with_no_match_says_so()
    {
        var page = await _f.Shown(Token);

        page.SearchText = "nothing-like-this";

        Assert.Equal(("", true), (Refs(page), page.ShowBoardEmpty));
        Assert.Contains("nothing-like-this", page.BoardEmptyText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_saved_search_shows_its_count_and_is_there_after_a_restart()
    {
        var page = await _f.ShownWithPreferences(Token);
        page.SearchText = "repo:acme/web";

        await page.SaveSearch();
        var again = await _f.ShownWithPreferences(Token);

        var saved = Assert.Single(again.Searches);
        Assert.Equal(("repo:acme/web", 2), (saved.Query, saved.Count));
        Assert.False(page.CanSaveSearch);

        await again.RemoveSearch(saved);

        Assert.Empty((await _f.ShownWithPreferences(Token)).Searches);
    }

    [Fact]
    public async Task Enter_on_a_pasted_link_opens_that_pull_request()
    {
        var page = await _f.Shown(Token);
        ReviewOpenRequestedEventArgs? asked = null;
        page.OpenRequested += (_, e) => asked = e;
        page.SearchText = "https://github.com/acme/api/pull/9";

        Assert.True(page.SubmitSearch());

        Assert.Equal(Navigation.DeepLink.ForReview("acme/api", 9), asked!.Link);
        Assert.False(page.CanSaveSearch);
    }
}

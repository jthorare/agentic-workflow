using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.ReviewPage;

/// <summary>"Next pull request" (issue 2980): the next one of the list the page was opened from, and a designed end.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewNextTests
{
    private readonly ReviewPageFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_page_opened_without_a_list_offers_no_next()
    {
        var page = await _f.Opened("full", static _ => { }, Token);

        Assert.False(page.ShowsNext);
        Assert.False(page.PressNext());
    }

    [Fact]
    public async Task Next_asks_for_the_one_after_this_in_the_lists_order()
    {
        var page = await Opened([("acme/web", 3), (ReviewPageFixture.Repo, ReviewPageFixture.Number), ("acme/api", 9)]);
        ReviewNextEventArgs? asked = null;
        page.NextRequested += (_, e) => asked = e;

        Assert.Equal(("2 of 3", Labels.ReviewNext), (page.PlaceText, page.NextText));
        Assert.True(page.PressNext());

        Assert.Equal(("acme/api", 9), (asked!.Repo, asked.Number));
    }

    [Fact]
    public async Task The_last_one_says_so_and_goes_back_to_the_list()
    {
        var page = await Opened([("acme/web", 3), (ReviewPageFixture.Repo, ReviewPageFixture.Number)]);
        var back = 0;
        var next = 0;
        page.BackRequested += (_, _) => back++;
        page.NextRequested += (_, _) => next++;

        Assert.Equal(("2 of 2, the last one", Labels.ReviewBackToList), (page.PlaceText, page.NextText));
        Assert.True(page.PressNext());

        Assert.Equal((1, 0), (back, next));
    }

    private async Task<ReviewPageViewModel> Opened(IReadOnlyList<(string Repo, int Number)> trail)
    {
        var page = await _f.Opened("full", static _ => { }, Token);
        page.Trail = trail;
        return page;
    }
}

using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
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
    public async Task Next_takes_a_started_chat_along_to_the_next_pull_request()
    {
        // why: the setup golden lists the repo "demo"; the page is on acme/api, and the chat starts only in a repo the profile lists
        _f.Server.SetupAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, GoldenFiles.Api("setup", "all-done").Replace("\"repo\": \"demo\"", "\"repo\": \"api\"", StringComparison.Ordinal));
        var page = await Opened([(ReviewPageFixture.Repo, ReviewPageFixture.Number), ("acme/web", 3)]);
        await page.Chat.Start(Token);
        page.NextRequested += (_, e) => page.Chat.Bind(ReviewPageFixture.Url, e.Repo, e.Number, "https://github.com/" + e.Repo + "/pull/" + e.Number.ToString(System.Globalization.CultureInfo.InvariantCulture), "Title");

        Assert.True(page.PressNext());

        Assert.Equal((ReviewChatState.Live, true), (page.Chat.State, page.Chat.CameAlong));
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

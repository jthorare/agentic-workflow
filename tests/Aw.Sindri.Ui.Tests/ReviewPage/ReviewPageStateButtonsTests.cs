using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Setup;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.ReviewPage;

/// <summary>Each whole-page refusal has the one button that fixes it (#3065): not found has Back and Open on GitHub, not synced has Add this repo, a failed read has Try again.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewPageStateButtonsTests
{
    private readonly ReviewPageFixture _f = new();
    private readonly FakeFolderPicker _folders = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ReviewPageViewModel> OpenedWithFolders()
    {
        var page = new ReviewPageViewModel(_f.Server, _f.Memory, _folders);
        await page.Open(ReviewPageFixture.Url, ReviewPageFixture.Repo, ReviewPageFixture.Number, Token);
        return page;
    }

    [Fact]
    public async Task Not_found_has_no_Try_again_and_Open_on_GitHub_goes_to_the_PR()
    {
        _f.Refuse("not-found");

        var page = await _f.Opened(Token);

        Assert.Equal((false, false, "https://github.com/acme/api/pull/2071"), (page.ShowsTryAgain, page.ShowsAddRepo, page.PrUrl));
    }

    [Fact]
    public async Task A_failed_read_has_Try_again()
    {
        _f.Server.GoDown();

        var page = await _f.Opened(Token);

        Assert.True(page.ShowsTryAgain);
    }

    [Fact]
    public async Task Not_synced_has_Add_this_repo_in_place_of_Try_again()
    {
        _f.Refuse("not-synced");

        var page = await _f.Opened(Token);

        Assert.Equal((true, false, "Add this repo"), (page.ShowsAddRepo, page.ShowsTryAgain, page.AddRepoText));
    }

    [Fact]
    public async Task Add_this_repo_asks_for_the_folder_and_adds_it_through_the_setup_route()
    {
        _f.Refuse("not-synced");
        _folders.Queue("/home/me/other");
        var page = await OpenedWithFolders();

        await page.AddRepo(Token);

        Assert.Equal([new AddRepoRequest("/home/me/other")], _f.Server.AddedRepos);
        Assert.True(page.ShowsTryAgain);   // the add is a job: the page can be read again once it ran
    }

    [Fact]
    public async Task Add_this_repo_without_a_chosen_folder_sends_nothing()
    {
        _f.Refuse("not-synced");
        var page = await OpenedWithFolders();

        await page.AddRepo(Token);

        Assert.Empty(_f.Server.AddedRepos);
    }

    [Fact]
    public async Task A_refused_add_says_why_in_words_and_keeps_the_button()
    {
        _f.Refuse("not-synced");
        _f.Server.AddRepoAnswer = RouteAnswer.Problem(HttpStatusCode.BadRequest, "SND-SETUP-001", "not a git folder");
        _folders.Queue("/home/me/other");
        var page = await OpenedWithFolders();

        await page.AddRepo(Token);

        Assert.Equal(("That folder isn't a git checkout, or can't be read.", true), (page.StateText, page.ShowsAddRepo));
    }
}

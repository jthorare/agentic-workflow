using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.ReviewPage;

/// <summary>The review page's Files pane over the served page (#5525 R2): Viewed marks kept per PR, the opened notice and a click in the tree.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewFilesPageTests
{
    private readonly ReviewPageFixture _f = new();
    private readonly Preferences _prefs = new(new InMemoryPreferencesStore());

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ReviewPageViewModel> Open()
    {
        _f.Serve("full");
        var page = new ReviewPageViewModel(_f.Server, _f.Memory, _prefs) { IsWide = true };
        await page.Open(ReviewPageFixture.Url, ReviewPageFixture.Repo, ReviewPageFixture.Number, Token);
        return page;
    }

    [Fact]
    public async Task A_Viewed_mark_is_kept_for_that_PR_and_the_next_open_shows_it()
    {
        var page = await Open();
        var file = page.Diff.Groups.SelectMany(static g => g.Files).First(static f => !f.IsContentsHidden && f.Hunks.Count > 0);

        file.IsViewed = true;
        await _prefs.Flush();

        var stored = (await _prefs.Load(Token)).ReviewsViewed;
        Assert.Equal([file.Path], stored?["acme/api#2071"].Keys, StringComparer.Ordinal);
        var again = await Open();
        var same = again.Diff.Groups.SelectMany(static g => g.Files).Single(f => string.Equals(f.Path, file.Path, StringComparison.Ordinal));
        Assert.Equal((true, true), (same.IsViewed, same.IsFolded));
    }

    [Fact]
    public async Task Clearing_the_last_mark_removes_the_PR_from_the_file()
    {
        var page = await Open();
        var file = page.Diff.Groups.SelectMany(static g => g.Files).First();
        file.IsViewed = true;
        file.IsViewed = false;
        await _prefs.Flush();

        Assert.Empty((await _prefs.Load(Token)).ReviewsViewed ?? new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Opening_the_page_says_which_head_it_showed()
    {
        ReviewOpenedEventArgs? opened = null;
        _f.Serve("full");
        var page = new ReviewPageViewModel(_f.Server, _f.Memory, _prefs);
        page.Opened += (_, e) => opened = e;

        await page.Open(ReviewPageFixture.Url, ReviewPageFixture.Repo, ReviewPageFixture.Number, Token);

        Assert.Equal((ReviewPageFixture.Repo, ReviewPageFixture.Number), (opened?.Repo, opened?.Number));
        Assert.False(string.IsNullOrEmpty(opened?.HeadSha));
    }

    [Fact]
    public async Task A_click_on_a_file_in_the_tree_unfolds_it_and_asks_for_focus_on_its_header()
    {
        var page = await Open();
        var file = page.Diff.Groups.SelectMany(static g => g.Files).First();
        file.IsFolded = true;

        page.RevealFile(file.Path);

        Assert.Equal((false, ReviewFocusRegion.FileNote, file.Path), (file.IsFolded, page.Focus.Region, page.Focus.Key));
    }
}

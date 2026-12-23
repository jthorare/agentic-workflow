using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.Reviews;

/// <summary>The shown Reviews page reads its list again by itself while a row's CI runs or is unread (#5996): on a quiet box no event comes, and the server asks GitHub only for a list that was read.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewsCiReadAgainTests
{
    private readonly ReviewsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The served list with one CI word on every row.
    private static JsonNode With(string ci)
    {
        var list = ReviewsFixture.Golden("some");
        foreach (var row in list["groups"]!.AsArray().SelectMany(static g => g!["sections"]!.AsArray()).SelectMany(static s => s!["rows"]!.AsArray()))   // why: the golden's shape
        {
            row!["ci"] = ci;   // why: the golden's shape
        }

        return list;
    }

    private static ReviewRowViewModel First(ReviewsPageViewModel page) => page.Groups[0].Sections[0].Rows[0];

    private async Task Advance(ReviewsPageViewModel page, TimeSpan elapsed)
    {
        // Advancing the clock can complete this read and schedule the next one before Advance returns.
        var pending = page.ReadAgain;
        _f.Clock.Advance(elapsed);
        await pending.WaitAsync(Token);
    }

    [Theory]
    [InlineData("running", "running")]
    [InlineData("notRead", "not read")]
    public async Task While_CI_runs_or_is_unread_the_page_reads_again_each_minute_and_stops_once_it_is_known(string ci, string shown)
    {
        _f.Serve(With(ci));
        var page = await _f.Shown(Token);
        Assert.Equal((1, shown), (_f.Server.ReviewsCalls, First(page).Ci));

        await Advance(page, ReviewsPageViewModel.CiEvery);
        Assert.Equal(2, _f.Server.ReviewsCalls);

        _f.Serve(With("pass"));
        await Advance(page, ReviewsPageViewModel.CiEvery);
        Assert.Equal((3, "passing"), (_f.Server.ReviewsCalls, First(page).Ci));

        await Advance(page, ReviewsPageViewModel.CiEvery);
        Assert.Equal(3, _f.Server.ReviewsCalls);
    }

    [Fact]
    public async Task A_page_that_is_not_shown_does_not_read_by_itself()
    {
        _f.Serve(With("running"));
        var page = await _f.Shown(Token);

        page.SetShown(shown: false);
        await Advance(page, ReviewsPageViewModel.CiEvery);

        Assert.Equal(1, _f.Server.ReviewsCalls);
    }

    [Fact]
    public async Task A_read_after_an_event_starts_the_minute_anew()
    {
        _f.Serve(With("running"));
        var page = await _f.Shown(Token);

        _f.Clock.Advance(ReviewsPageViewModel.CiEvery / 2);
        await page.Refresh(ReviewsFixture.Url, Token);
        _f.Clock.Advance(ReviewsPageViewModel.CiEvery / 2);
        Assert.Equal(2, _f.Server.ReviewsCalls);

        await Advance(page, ReviewsPageViewModel.CiEvery / 2);
        Assert.Equal(3, _f.Server.ReviewsCalls);
    }
}

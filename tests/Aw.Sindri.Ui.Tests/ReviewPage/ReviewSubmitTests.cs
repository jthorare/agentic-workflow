using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.ReviewPage;

/// <summary>Writing a review on the pull request page (parity row 94): one press sends once, for the commit on screen, and a failed send keeps the text.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewSubmitTests
{
    private readonly ReviewPageFixture _f = new();
    private readonly Preferences _preferences = new(new InMemoryPreferencesStore());

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ReviewPageViewModel> Opened()
    {
        var page = new ReviewPageViewModel(_f.Server, _f.Memory, _preferences, clock: _f.Clock);
        await page.Open(ReviewPageFixture.Url, ReviewPageFixture.Repo, ReviewPageFixture.Number, Token);
        return page;
    }

    private static async Task<ReviewPageViewModel> Write(ReviewPageViewModel page, string verdict, string text)
    {
        page.Submit.Open(verdict);
        page.Submit.Body = text;
        await Task.Yield();
        return page;
    }

    [Fact]
    public async Task A_request_for_changes_goes_once_for_the_commit_on_screen()
    {
        var page = await Write(await Opened(), "request_changes", "Please keep the retry budget.");

        await page.Submit.Send(Token);

        var (repo, number, send) = Assert.Single(_f.Server.ReviewSubmits);
        Assert.Equal((ReviewPageFixture.Repo, ReviewPageFixture.Number, "request_changes", "Please keep the retry budget."), (repo, number, send.Verdict, send.Body));
        Assert.Equal((string?)ReviewPageFixture.Golden("full")["pr"]!["head"]!["sha"], send.ExpectedHead);
        Assert.Equal((false, string.Empty, Labels.ReviewSubmitSent), (page.Submit.IsOpen, page.Submit.Body, page.Submit.Status));
    }

    [Fact]
    public async Task A_second_press_while_the_first_is_on_its_way_sends_nothing()
    {
        var page = await Write(await Opened(), "approve", string.Empty);
        _f.Server.SubmitPullReviewGate = new TaskCompletionSource();

        var first = page.Submit.Send(Token);
        Assert.False(page.Submit.CanSend);
        var second = page.Submit.Send(Token);
        _f.Server.SubmitPullReviewGate.SetResult();
        await Task.WhenAll(first, second);

        _ = Assert.Single(_f.Server.ReviewSubmits);
    }

    [Fact]
    public async Task A_failed_send_keeps_the_text_and_the_retry_goes_under_the_same_id_also_after_a_restart()
    {
        var page = await Write(await Opened(), "comment", "One question.");
        _f.Server.SubmitPullReviewAnswer = new RouteAnswer(HttpStatusCode.ServiceUnavailable, """{"title":"SND-REVIEW-015","status":503,"detail":"no answer"}""");
        await page.Submit.Send(Token);
        Assert.Equal("One question.", page.Submit.Body);
        Assert.NotEqual(Labels.ReviewSubmitSent, page.Submit.Status, StringComparer.Ordinal);

        var restarted = await Opened();

        Assert.Equal((true, "One question."), (restarted.Submit.IsOpen, restarted.Submit.Body));
        await restarted.Submit.Send(Token);
        Assert.Equal(_f.Server.ReviewSubmits[0].Send.ClientRequestId, _f.Server.ReviewSubmits[1].Send.ClientRequestId);
    }

    [Theory]
    [InlineData("One question.", true)]
    [InlineData("Two questions.", false)]
    public async Task A_retry_that_GitHub_already_has_closes_the_box_only_when_the_text_is_the_same(string retried, bool closed)
    {
        var page = await Write(await Opened(), "comment", "One question.");
        _f.Server.SubmitPullReviewAnswer = new RouteAnswer(HttpStatusCode.ServiceUnavailable, """{"title":"SND-REVIEW-015","status":503,"detail":"no answer"}""");
        await page.Submit.Send(Token);
        page.Submit.Body = retried;
        _f.Server.SubmitPullReviewAnswer = new RouteAnswer(HttpStatusCode.OK, """{"already":true}""");

        await page.Submit.Send(Token);

        Assert.Equal((!closed, closed ? string.Empty : retried, closed ? Labels.ReviewSubmitSent : Labels.ReviewSubmitAlready), (page.Submit.IsOpen, page.Submit.Body, page.Submit.Status));
    }

    [Fact]
    public async Task A_new_commit_since_the_box_was_opened_stops_the_send_once()
    {
        var page = await Write(await Opened(), "comment", "About the first commit.");
        var newer = ReviewPageFixture.Golden("full");
        newer["pr"]!["head"]!["sha"] = new string('b', 40);
        _f.Serve(newer);
        await page.Reload(Token);

        await page.Submit.Send(Token);

        Assert.Empty(_f.Server.ReviewSubmits);
        Assert.Equal((Labels.ReviewSubmitMoved, "About the first commit."), (page.Submit.Status, page.Submit.Body));
        await page.Submit.Send(Token);
        Assert.Equal(new string('b', 40), Assert.Single(_f.Server.ReviewSubmits).Send.ExpectedHead);
    }

    [Fact]
    public async Task Nothing_can_be_sent_while_the_shown_commit_may_be_old()
    {
        var page = await Write(await Opened(), "comment", "Text.");
        _f.Serve("offline-cached");
        await page.Reload(Token);

        Assert.Equal((false, false), (page.CommentEnabled, page.Submit.CanSend));
        await page.Submit.Send(Token);
        Assert.Empty(_f.Server.ReviewSubmits);
    }
}

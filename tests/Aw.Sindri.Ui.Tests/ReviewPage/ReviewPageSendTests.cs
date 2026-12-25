using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Reviews;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.ReviewPage;

/// <summary>Sending a review from the page (issue 3099): one press sends once, and the person's words stay until GitHub has them.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewPageSendTests
{
    private const string File = "src/Api/A/A.Core/X.cs";
    private readonly ReviewPageFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ReviewDiffLineViewModel Line(ReviewPageViewModel page, int number, bool removed = false) =>
        page.Diff.Groups.SelectMany(g => g.Files).Single(f => string.Equals(f.Path, File, StringComparison.Ordinal))
            .Hunks.SelectMany(h => h.Lines).First(l => l.IsRemoved == removed && l.Number == number);

    private static void Write(ReviewPageViewModel page, int number, string text)
    {
        var line = Line(page, number);
        page.Comment(line);
        line.Comment!.Body = text;
    }

    private void Answer(string outcome) => _f.Server.ReviewSendAnswer = new RouteAnswer(HttpStatusCode.OK, $$"""{"outcome":"{{outcome}}"}""");

    private void Fail() => _f.Server.ReviewSendAnswer = new RouteAnswer(HttpStatusCode.ServiceUnavailable, """{"code":"SND-FORGE-004","detail":"github can't be reached"}""");

    [Fact]
    public async Task Three_comments_and_an_approval_are_one_send_and_then_nothing_is_left()
    {
        var page = await _f.Opened(Token);
        Write(page, 11, "one");
        Write(page, 12, "two");
        Write(page, 13, "three");

        Assert.Equal("3 comments not sent yet", page.Draft.PendingText);

        await page.SendReview("approve", Token);

        var send = Assert.Single(_f.Server.ReviewSends);
        Assert.Equal(("approve", "a1b2c3d4e5f60718293a4b5c6d7e8f9012345678"), (send.Verdict, send.Head));
        Assert.Equal([new ReviewCommentSend(File, 11, "one"), new ReviewCommentSend(File, 12, "two"), new ReviewCommentSend(File, 13, "three")], send.Comments);
        Assert.Equal((string.Empty, "Sent to GitHub."), (page.Draft.PendingText, page.Draft.Outcome));
        Assert.Null(Line(page, 11).Comment);
    }

    [Fact]
    public async Task A_failed_send_keeps_the_text_says_so_and_the_retry_has_the_same_id()
    {
        var page = await _f.Opened(Token);
        page.Draft.Body = "Looks off";
        Write(page, 11, "why");
        Fail();

        await page.SendReview("comment", Token);

        Assert.StartsWith("Not sent.", page.Draft.Outcome, StringComparison.Ordinal);
        Assert.Equal(("Looks off", "why"), (page.Draft.Body, Line(page, 11).Comment!.Body));

        Answer("sent");
        await page.SendReview("comment", Token);

        Assert.Equal(_f.Server.ReviewSends[0].Send, _f.Server.ReviewSends[1].Send);
        Assert.Equal(string.Empty, page.Draft.Body);
    }

    [Fact]
    public async Task Text_changed_after_a_send_that_did_arrive_stays_and_the_next_press_has_a_new_id()
    {
        var page = await _f.Opened(Token);
        page.Draft.Body = "first";
        Fail();
        await page.SendReview("comment", Token);
        page.Draft.Body = "first, and more";
        Answer("already-sent");

        await page.SendReview("comment", Token);

        Assert.Equal("first, and more", page.Draft.Body);
        Answer("sent");
        await page.SendReview("comment", Token);
        Assert.NotEqual(_f.Server.ReviewSends[1].Send, _f.Server.ReviewSends[2].Send, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_pull_request_that_moved_on_is_read_again_and_keeps_the_comments()
    {
        var page = await _f.Opened(Token);
        Write(page, 11, "why");
        Answer("moved");

        await page.SendReview("approve", Token);

        Assert.Equal(2, _f.Server.ReviewPageReads.Count);
        Assert.StartsWith("The pull request has new commits.", page.Draft.Outcome, StringComparison.Ordinal);
        Assert.Equal("why", Line(page, 11).Comment!.Body);
    }

    [Fact]
    public async Task A_second_press_while_the_first_is_on_its_way_sends_nothing()
    {
        var page = await _f.Opened(Token);
        _f.Server.ReviewSendGate = new TaskCompletionSource();

        var first = page.SendReview("approve", Token);
        await page.SendReview("approve", Token);
        _f.Server.ReviewSendGate.SetResult();
        await first;

        _ = Assert.Single(_f.Server.ReviewSends);
    }

    [Fact]
    public async Task A_removed_line_takes_no_comment_and_your_own_PR_takes_no_approval()
    {
        _f.Serve("own-pr");
        var page = await _f.Opened(Token);
        var removed = Line(page, 11, removed: true);

        page.Comment(removed);
        await page.SendReview("approve", Token);

        Assert.Null(removed.Comment);
        Assert.Empty(_f.Server.ReviewSends);
    }

    [Fact]
    public async Task Words_and_the_id_of_a_send_without_an_answer_survive_a_restart()
    {
        var store = new InMemoryPreferencesStore();
        var preferences = new Preferences(store);
        var page = new ReviewPageViewModel(_f.Server, _f.Memory, preferences) { IsWide = true };
        await page.Open(ReviewPageFixture.Url, ReviewPageFixture.Repo, ReviewPageFixture.Number, Token);
        Write(page, 11, "why");
        Fail();
        await page.SendReview("comment", Token);
        await preferences.Flush();

        var next = new ReviewPageViewModel(_f.Server, _f.Memory, new Preferences(store)) { IsWide = true };
        await next.Open(ReviewPageFixture.Url, ReviewPageFixture.Repo, ReviewPageFixture.Number, Token);
        Assert.Equal("why", Line(next, 11).Comment!.Body);
        Answer("sent");
        await next.SendReview("comment", Token);

        Assert.Equal(_f.Server.ReviewSends[0].Send, _f.Server.ReviewSends[1].Send);
    }

    [Fact]
    public async Task A_retry_after_new_commits_does_not_say_GitHub_has_the_review()
    {
        var page = await _f.Opened(Token);
        page.Draft.Body = "why";
        Fail();
        await page.SendReview("approve", Token);
        var moved = ReviewPageFixture.Golden("full");
        moved["pr"]!["head"]!["sha"] = new string('b', 40);
        _f.Serve(moved);
        await page.Open(ReviewPageFixture.Url, ReviewPageFixture.Repo, ReviewPageFixture.Number, Token);
        Answer("already-sent");

        await page.SendReview("approve", Token);

        Assert.StartsWith("GitHub already has the review from your earlier press.", page.Draft.Outcome, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_later_try_that_did_arrive_is_not_left_to_post_twice()
    {
        var page = await _f.Opened(Token);
        Fail();
        page.Draft.Body = "v1";
        await page.SendReview("comment", Token);
        page.Draft.Body = "v2";
        await page.SendReview("comment", Token);
        Answer("already-sent");

        await page.SendReview("comment", Token);

        Assert.Equal((string.Empty, "GitHub already has this review."), (page.Draft.Body, page.Draft.Outcome));
    }

    [Fact]
    public async Task A_read_of_the_preferences_that_fails_brings_no_other_draft_and_writes_over_none()
    {
        var store = new FailingPreferencesStore();
        var page = await OpenedOn(new Preferences(store), ReviewPageFixture.Number);
        page.Draft.Body = "for one";
        await Open(page, ReviewPageFixture.Number + 1);
        page.Draft.Body = "kept for two";
        await page.SaveDraft();
        var later = await OpenedOn(new Preferences(store), ReviewPageFixture.Number);
        store.Fails = true;
        await Open(later, ReviewPageFixture.Number + 1);

        Assert.Equal(string.Empty, later.Draft.Body);
        store.Fails = false;
        later.Draft.Body = "new words";
        await later.SaveDraft();
        await Open(later, ReviewPageFixture.Number + 1);

        Assert.Equal("kept for two\nnew words", later.Draft.Body);
    }

    [Fact]
    public async Task Typing_is_saved_once_after_a_pause()
    {
        var store = new InMemoryPreferencesStore();
        var preferences = new Preferences(store);
        var page = await OpenedOn(preferences, ReviewPageFixture.Number);
        await preferences.Flush();
        var before = store.Writes;

        page.Draft.Body = "a";
        page.Draft.Body = "ab";
        page.Draft.Body = "abc";
        await preferences.Flush();
        var during = store.Writes - before;
        _f.Clock.Advance(TimeSpan.FromSeconds(1));
        await preferences.Flush();

        Assert.Equal((0, 1), (during, store.Writes - before));
    }

    [Fact]
    public async Task Leaving_the_page_saves_what_was_typed_at_once()
    {
        var store = new InMemoryPreferencesStore();
        var preferences = new Preferences(store);
        var page = await OpenedOn(preferences, ReviewPageFixture.Number);
        page.Draft.Body = "why";

        page.Cancel();
        await preferences.Flush();

        var next = await OpenedOn(new Preferences(store), ReviewPageFixture.Number);
        Assert.Equal("why", next.Draft.Body);
    }

    private async Task<ReviewPageViewModel> OpenedOn(Preferences preferences, int number)
    {
        var page = new ReviewPageViewModel(_f.Server, _f.Memory, preferences, clock: _f.Clock) { IsWide = true };
        await Open(page, number);
        return page;
    }

    private static Task Open(ReviewPageViewModel page, int number) => page.Open(ReviewPageFixture.Url, ReviewPageFixture.Repo, number, Token);

    private sealed class FailingPreferencesStore : IPreferencesStore
    {
        private readonly InMemoryPreferencesStore _inner = new();

        public bool Fails { get; set; }

        public string Location => _inner.Location;

        public ValueTask<byte[]?> Read(CancellationToken cancellationToken) => Fails ? throw new IOException("made-up read failure") : _inner.Read(cancellationToken);

        public ValueTask Write(byte[] contents, CancellationToken cancellationToken) => _inner.Write(contents, cancellationToken);
    }

    [Fact]
    public async Task The_page_shows_the_pull_requests_text()
    {
        var page = await _f.Opened(Token);

        Assert.Contains("proof: ran it on the fixture", page.PrText, StringComparison.Ordinal);
    }
}

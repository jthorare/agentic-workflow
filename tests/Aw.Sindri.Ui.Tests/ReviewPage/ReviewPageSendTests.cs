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
    private readonly ReviewPageFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private void Answer(string outcome) => _f.Server.ReviewSendAnswer = new RouteAnswer(HttpStatusCode.OK, $$"""{"outcome":"{{outcome}}"}""");

    private void Fail() => _f.Server.ReviewSendAnswer = new RouteAnswer(HttpStatusCode.ServiceUnavailable, """{"code":"SND-FORGE-004","detail":"github can't be reached"}""");

    [Fact]
    public async Task An_approval_is_one_send_with_the_head_and_the_text_and_then_nothing_is_left()
    {
        var page = await _f.Opened(Token);
        page.Draft.Body = "Looks right";

        await page.SendReview("approve", Token);

        var send = Assert.Single(_f.Server.ReviewSends);
        Assert.Equal(("approve", "a1b2c3d4e5f60718293a4b5c6d7e8f9012345678", "Looks right"), (send.Verdict, send.Head, send.Body));
        Assert.Equal((string.Empty, "Sent to GitHub."), (page.Draft.Body, page.Draft.Outcome));
    }

    [Fact]
    public async Task A_failed_send_keeps_the_text_says_so_and_the_retry_has_the_same_id()
    {
        var page = await _f.Opened(Token);
        page.Draft.Body = "Looks off";
        Fail();

        await page.SendReview("comment", Token);

        Assert.StartsWith("Not sent.", page.Draft.Outcome, StringComparison.Ordinal);
        Assert.Equal("Looks off", page.Draft.Body);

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
    public async Task A_pull_request_that_moved_on_is_read_again_and_keeps_the_text()
    {
        var page = await _f.Opened(Token);
        page.Draft.Body = "why";
        Answer("moved");

        await page.SendReview("approve", Token);

        Assert.Equal(2, _f.Server.ReviewPageReads.Count);
        Assert.StartsWith("The pull request has new commits.", page.Draft.Outcome, StringComparison.Ordinal);
        Assert.Equal("why", page.Draft.Body);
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
    public async Task Your_own_pull_request_takes_no_approval()
    {
        _f.Serve("own-pr");
        var page = await _f.Opened(Token);

        await page.SendReview("approve", Token);

        Assert.Empty(_f.Server.ReviewSends);
    }

    [Fact]
    public async Task Words_and_the_id_of_a_send_without_an_answer_survive_a_restart()
    {
        var store = new InMemoryPreferencesStore();
        var preferences = new Preferences(store);
        var page = new ReviewPageViewModel(_f.Server, _f.Memory, preferences) { IsWide = true };
        await page.Open(ReviewPageFixture.Url, ReviewPageFixture.Repo, ReviewPageFixture.Number, Token);
        page.Draft.Body = "why";
        Fail();
        await page.SendReview("comment", Token);
        await preferences.Flush();

        var next = new ReviewPageViewModel(_f.Server, _f.Memory, new Preferences(store)) { IsWide = true };
        await next.Open(ReviewPageFixture.Url, ReviewPageFixture.Repo, ReviewPageFixture.Number, Token);
        Assert.Equal("why", next.Draft.Body);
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
        await page.SendReview("approve", Token);
        Answer("already-sent");

        await page.SendReview("approve", Token);

        Assert.StartsWith("GitHub already has the review from your earlier press.", page.Draft.Outcome, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_retry_deletes_only_what_every_try_held()
    {
        var page = await _f.Opened(Token);
        Fail();
        page.Draft.Body = "v1";
        await page.SendReview("comment", Token);
        page.Draft.Body = "v2";
        await page.SendReview("comment", Token);
        Answer("already-sent");

        await page.SendReview("comment", Token);

        Assert.Equal("v2", page.Draft.Body);
        Assert.StartsWith("GitHub already has the review from your earlier press.", page.Draft.Outcome, StringComparison.Ordinal);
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
    public async Task Words_typed_after_a_failed_read_are_saved_once_reading_works_again()
    {
        var store = new FailingPreferencesStore();
        var later = await OpenedAfterAFailedRead(store);
        later.Draft.Body = "new words";

        await later.SaveDraft();

        var next = await OpenedOn(new Preferences(store), ReviewPageFixture.Number + 1);
        Assert.Equal("kept for two\nnew words", next.Draft.Body);
    }

    [Fact]
    public async Task A_press_that_brings_a_saved_draft_back_sends_nothing_yet()
    {
        var store = new FailingPreferencesStore();
        var later = await OpenedAfterAFailedRead(store);

        await later.SendReview("approve", Token);

        Assert.Empty(_f.Server.ReviewSends);
        Assert.Equal("kept for two", later.Draft.Body);
        Assert.StartsWith("Your saved draft was read back.", later.Draft.Outcome, StringComparison.Ordinal);
    }

    // a draft of the next PR is stored; the page is opened on it while the read fails, and reading works again after
    private async Task<ReviewPageViewModel> OpenedAfterAFailedRead(FailingPreferencesStore store)
    {
        var page = await OpenedOn(new Preferences(store), ReviewPageFixture.Number + 1);
        page.Draft.Body = "kept for two";
        await page.SaveDraft();
        var later = await OpenedOn(new Preferences(store), ReviewPageFixture.Number);
        store.Fails = true;
        await Open(later, ReviewPageFixture.Number + 1);
        store.Fails = false;
        return later;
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

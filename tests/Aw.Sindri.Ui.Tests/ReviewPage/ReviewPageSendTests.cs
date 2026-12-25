using System.Net;
using System.Text.Json.Nodes;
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
    private const string Shifted = "@@ -10,3 +10,7 @@\n+var z = 0;\n var a = 1;\n-var b = 2;\n+var b = 3;\n+var c = 4;\n+var d = 5;\n+var e = 6;";
    private const string Twin = "@@ -10,3 +10,9 @@\n var a = 1;\n+var x = 1;\n+var c = 4;\n+var y = 2;\n-var b = 2;\n+var b = 3;\n+var c = 4;\n+var d = 5;\n+var e = 6;";
    private const string Edited = "@@ -10,3 +10,6 @@\n var a = 1;\n-var b = 2;\n+var b = 3;\n+var c = 4;\n+var d = 50;\n+var e = 6;";
    private const string Gone = "@@ -10,3 +10,5 @@\n var a = 1;\n-var b = 2;\n+var b = 3;\n+var d = 5;\n+var e = 6;";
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

    [Fact]
    public async Task A_draft_stored_without_comments_is_read_and_nothing_else_is_lost()
    {
        var store = new InMemoryPreferencesStore();
        await store.Write("""{"version":1,"reviewsDrafts":{"acme/api#2071":{"body":"half a review"}}}"""u8.ToArray(), Token);

        var page = await OpenedOn(new Preferences(store), ReviewPageFixture.Number);

        Assert.Equal("half a review", page.Draft.Body);
    }

    [Theory]
    [InlineData(Edited, 12)]
    [InlineData(Shifted, 13)]
    [InlineData(Twin, 15)]
    public async Task A_comment_follows_its_line_and_not_another_one_with_the_same_text(string patch, int line)
    {
        var page = await _f.Opened(Token);
        Write(page, 12, "why");

        await Reread(page, patch);
        await page.SendReview("comment", Token);

        Assert.Equal([new ReviewCommentSend(File, line, "why")], Assert.Single(_f.Server.ReviewSends).Comments);
    }

    [Fact]
    public async Task A_comment_whose_line_is_gone_is_listed_and_nothing_is_sent()
    {
        var page = await _f.Opened(Token);
        Write(page, 12, "why");

        await Reread(page, Gone);
        await page.SendReview("comment", Token);

        Assert.Empty(_f.Server.ReviewSends);
        Assert.Equal("why", Assert.Single(page.Draft.Adrift).Body);
    }

    [Fact]
    public async Task A_diff_that_could_not_be_read_loses_no_comment_and_says_why_nothing_was_sent()
    {
        var page = await _f.Opened(Token);
        Write(page, 12, "why");
        var json = ReviewPageFixture.Golden("full");
        json["diff"]!["state"] = "error";
        json["diff"]!["groups"] = new JsonArray();
        _f.Serve(json);
        await Open(page, ReviewPageFixture.Number);

        await page.SendReview("approve", Token);

        Assert.Empty(_f.Server.ReviewSends);
        Assert.Empty(page.Draft.Adrift);
        Assert.StartsWith("The diff couldn't be read", page.Draft.Outcome, StringComparison.Ordinal);
        Assert.Equal("1 comment not sent yet", page.Draft.PendingText);
    }

    [Fact]
    public async Task A_line_that_moves_while_the_send_is_on_its_way_leaves_no_copy_behind()
    {
        var page = await _f.Opened(Token);
        Write(page, 12, "why");
        _f.Server.ReviewSendGate = new TaskCompletionSource();
        var send = page.SendReview("comment", Token);
        await Reread(page, Shifted);

        _f.Server.ReviewSendGate.SetResult();
        await send;

        Assert.Equal(string.Empty, page.Draft.PendingText);
    }

    [Fact]
    public async Task A_second_comment_with_the_same_words_is_not_taken_for_the_one_that_arrived()
    {
        var page = await _f.Opened(Token);
        Write(page, 11, "nit");
        Fail();
        await page.SendReview("comment", Token);
        Write(page, 12, "nit");
        Answer("already-sent");

        await page.SendReview("comment", Token);

        Assert.Null(Line(page, 11).Comment);
        Assert.Equal("nit", Line(page, 12).Comment!.Body);
    }

    [Fact]
    public async Task A_comment_moved_to_another_line_is_not_taken_for_the_one_that_arrived()
    {
        var page = await _f.Opened(Token);
        Write(page, 11, "typo");
        Fail();
        await page.SendReview("comment", Token);
        page.RemoveComment(Line(page, 11).Comment!);
        Write(page, 12, "typo");
        Answer("already-sent");

        await page.SendReview("comment", Token);

        Assert.Equal("typo", Line(page, 12).Comment?.Body);
    }

    [Fact]
    public async Task A_comment_stored_before_a_failed_read_comes_back()
    {
        var store = new FailingPreferencesStore();
        var page = await OpenedOn(new Preferences(store), ReviewPageFixture.Number);
        Write(page, 11, "why");
        await page.SaveDraft();
        var later = await OpenedOn(new Preferences(store), ReviewPageFixture.Number + 1);
        store.Fails = true;
        await Open(later, ReviewPageFixture.Number);

        store.Fails = false;
        later.Draft.Body = "more";
        await later.SaveDraft();

        Assert.Equal("why", Line(later, 11).Comment?.Body);
        await Open(later, ReviewPageFixture.Number);

        Assert.Equal("why", Line(later, 11).Comment!.Body);
    }

    private async Task Reread(ReviewPageViewModel page, string patch)
    {
        var json = ReviewPageFixture.Golden("full");
        json["pr"]!["head"]!["sha"] = new string('b', 40);
        var file = json["diff"]!["groups"]!.AsArray().SelectMany(g => g!["files"]!.AsArray()).Single(f => string.Equals(f!["path"]!.GetValue<string>(), File, StringComparison.Ordinal));
        file!["patch"] = patch;
        _f.Serve(json);
        await Open(page, ReviewPageFixture.Number);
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

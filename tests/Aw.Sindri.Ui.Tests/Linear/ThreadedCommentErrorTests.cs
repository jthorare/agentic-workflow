using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Linear;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>A reply that didn't land (boards spec D5): refused with its text kept, unknown with Retry on the same client id, and a session's refusal; and Linear's text drawn plain.</summary>
[Lane(TestLane.Unit)]
public sealed class ThreadedCommentErrorTests
{
    private const string Reply = "Then we agree.";

    private readonly ThreadedCommentFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<CommentThreadViewModel> Typed()
    {
        _ = await _f.Opened(Token);
        var thread = _f.Thread(ThreadedCommentFixture.Sam);
        thread.StartReply();
        thread.ReplyText = Reply;
        return thread;
    }

    [Fact]
    public async Task Linear_unreachable_keeps_the_box_open_with_its_text_and_says_nothing_was_changed()
    {
        var thread = await Typed();
        _f.Edit.Server.QueueLinearComment(RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-LINEAR-010", "Linear unreachable"));

        await thread.Post(Token);

        Assert.Equal(("Couldn't reach Linear, so nothing was changed. Try again.", true, Reply, true, true), (thread.ReplyError, thread.HasReplyError, thread.ReplyText, thread.ShowsReplyBox, thread.CanPost));
        _ = Assert.Single(thread.Replies);
    }

    [Fact]
    public async Task Typing_again_after_a_refusal_clears_the_banner()
    {
        var thread = await Typed();
        _f.Edit.Server.QueueLinearComment(RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-LINEAR-010", "Linear unreachable"));
        await thread.Post(Token);

        thread.ReplyText = Reply + "!";

        Assert.False(thread.HasReplyError);
    }

    [Fact]
    public async Task A_rate_limit_keeps_the_text_and_says_when_to_try_again()
    {
        var thread = await Typed();
        _f.Edit.Server.QueueLinearComment(RouteAnswer.Problem("linear-change", "rate-limited"));

        await thread.Post(Token);

        Assert.Equal(($"Linear's rate limit: try again after {LinearIssueEditFixture.Local("2026-01-01T10:06:00Z")}", Reply, true), (thread.ReplyError, thread.ReplyText, thread.CanPost));
    }

    [Fact]
    public async Task A_refusal_whose_code_has_no_words_of_its_own_shows_the_servers_message()
    {
        var thread = await Typed();
        _f.Edit.Server.QueueLinearComment(RouteAnswer.Problem(HttpStatusCode.BadRequest, "SND-LINEAR-006", "That comment is not on ENG-12."));

        await thread.Post(Token);

        Assert.Contains("That comment is not on ENG-12.", thread.ReplyError, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task No_confirmation_locks_the_box_asks_retry_and_retry_sends_the_same_client_id_text_and_parent(bool sindriSilent)
    {
        var thread = await Typed();
        _f.Edit.Server.QueueLinearComment(sindriSilent
            ? RouteAnswer.Problem(HttpStatusCode.GatewayTimeout, "SND-UI-002", "127.0.0.1:7410 didn't answer within 120 s")
            : RouteAnswer.Problem("linear-comment", "unknown"));

        await thread.Post(Token);
        var unknown = (thread.ReplyStatus, thread.CanRetry, thread.CanType, thread.CanPost, thread.ReplyText, _f.Edit.Sheet.HasUnsaved);
        thread.CancelReply();
        var kept = thread.ReplyText;
        await thread.Retry(Token);

        Assert.Equal(("Linear didn't confirm the reply. Retry?", true, false, false, Reply, true), unknown);
        Assert.Equal(Reply, kept);
        var sent = _f.Edit.Server.LinearComments;
        Assert.Equal(2, sent.Count);
        Assert.Equal((sent[0].ClientId, Reply, ThreadedCommentFixture.Sam), (sent[1].ClientId, sent[1].Body, sent[1].ParentId));
        Assert.Equal(("Replied", false, 2), (thread.ReplyStatus, thread.CanRetry, thread.Replies.Count));
    }

    // why: the reply is in Linear, so a second Reply would put it there twice (#5485)
    [Fact]
    public async Task A_record_warning_on_a_reply_closes_the_box_and_says_not_to_post_it_again()
    {
        var thread = await Typed();
        var served = RouteAnswer.Api("linear-comment", "applied");
        _f.Edit.Server.QueueLinearComment(served with { Body = served.Body.TrimEnd()[..^1].TrimEnd() + ",\n  \"warning\": \"SND-LEDGER-002\"\n}" });

        await thread.Post(Token);

        Assert.Equal(("Posted in Linear, but Sindri couldn't record it. Don't post it again.", string.Empty, false), (thread.ReplyStatus, thread.ReplyText, thread.ShowsReplyBox));
    }

    [Fact]
    public async Task While_a_reply_is_out_the_box_is_locked_post_says_sending_and_cancel_is_off()
    {
        var thread = await Typed();
        _f.Edit.Server.LinearCommentGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var posting = thread.Post(Token);
        var out_ = (thread.IsPosting, thread.CanType, thread.CanPost, thread.CanCancel, thread.PostText);
        _f.Edit.Server.LinearCommentGate.SetResult();
        await posting;

        Assert.Equal((true, false, false, false, "Sending…"), out_);
        Assert.Equal((false, "Reply"), (thread.IsPosting, thread.PostText));
    }

    [Fact]
    public async Task A_session_that_may_not_write_loses_every_reply_box_with_no_banner()
    {
        var thread = await Typed();
        _f.Edit.Server.QueueLinearComment(RouteAnswer.Refused());

        await thread.Post(Token);

        Assert.Equal((false, false, false, string.Empty), (_f.Edit.Sheet.Threads.CanReply, thread.ShowsReplyButton, thread.ShowsReplyBox, thread.ReplyError));
        Assert.False(_f.Thread(ThreadedCommentFixture.Run).ShowsReplyButton);
        Assert.False(_f.Edit.Sheet.HasUnsaved);
    }

    [Fact]
    public async Task An_answer_that_arrives_after_another_issue_took_the_sheet_is_ignored()
    {
        var thread = await Typed();
        _f.Edit.Server.LinearCommentGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var posting = thread.Post(Token);
        _f.Issue["key"] = "ENG-31";
        _f.Issue["comments"]!.AsArray().Clear();
        _f.Serve();
        _f.Edit.Sheet.Show("ENG-31");

        _f.Edit.Server.LinearCommentGate.SetResult();
        await posting;

        Assert.Empty(_f.Edit.Sheet.Threads.Threads);
        Assert.Empty(_f.Edit.Sheet.Comments);
    }

    [Fact]
    public async Task Escape_sequences_control_characters_and_bidi_marks_are_dropped_from_a_comments_author_and_body()
    {
        var first = _f.Issue["comments"]![0]!;
        first["author"]!["name"] = "Sam\u202E Lee\u0007";
        first["body"] = "\u001B[31mRED\u001B[0m \u202Etxet\u2069\u0000 ok\r\nsecond\u001B]0;title\u0007 line";
        _f.Serve();

        _ = await _f.Opened(Token);
        var head = _f.Thread(ThreadedCommentFixture.Sam).Head!;

        Assert.Equal(("Sam Lee", "RED txet ok\nsecond line"), (head.Author, ThreadedCommentFixture.Text(head)));
        Assert.Equal("Sam Lee", _f.Edit.Sheet.Comments[0].Author);
        Assert.Equal("Thread by Sam Lee, 1 reply", _f.Thread(ThreadedCommentFixture.Sam).Name);
    }

    [Fact]
    public async Task A_picture_in_a_reply_is_a_placeholder_and_only_a_web_link_is_a_link()
    {
        _f.Add("00000000-0000-4000-8000-0000000000f7", ThreadedCommentFixture.Sam, "![shot](https://img.example/a.png) see https://example.com/a and sindri://item/1", "2025-12-31T23:50:00.0000000Z");
        _f.Serve();

        _ = await _f.Opened(Token);
        var runs = _f.Thread(ThreadedCommentFixture.Sam).Replies[^1].Lines.SelectMany(l => l.Runs).ToList();

        Assert.Equal(["https://example.com/a"], runs.Where(r => r.IsLink).Select(r => r.Text), StringComparer.Ordinal);
        Assert.Contains("[image shot from img.example]", string.Concat(runs.Select(r => r.Text)), StringComparison.Ordinal);
    }
}

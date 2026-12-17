using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Linear;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>
/// A send Linear never confirmed may have landed, so the box stays locked with Retry until the text is posted or discarded, also when a Retry is refused or rate limited.
/// Handing the box back would post a second comment (a new client id) or lose an edit (Linear answers the old client id with the first text). The same rule for a thread's
/// reply box and for the sheet's comment box.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class LinearUnconfirmedRetryTests
{
    private const string Note = "Then we agree.";
    private const string Edited = "Then we agree, but not on restart.";

    private readonly ThreadedCommentFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private IReadOnlyList<LinearCommentSent> Sent => _f.Edit.Server.LinearComments;

    // Linear unreachable (the live read before the write failed), or a rate limit: neither says anything about the first send.
    private static RouteAnswer Refusal(bool rateLimited) => rateLimited
        ? RouteAnswer.Problem("linear-change", "rate-limited")
        : RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-LINEAR-010", "Linear unreachable");

    // Sam's thread after a reply with no confirmation and a Retry that was refused.
    private async Task<CommentThreadViewModel> RefusedReply(bool rateLimited)
    {
        _ = await _f.Opened(Token);
        var thread = _f.Thread(ThreadedCommentFixture.Sam);
        _f.Edit.Server.QueueLinearComment(RouteAnswer.Problem("linear-comment", "unknown"), Refusal(rateLimited));
        thread.StartReply();
        thread.ReplyText = Note;
        await thread.Post(Token);
        await thread.Retry(Token);
        return thread;
    }

    // The sheet after a comment with no confirmation and a Retry that was refused.
    private async Task<LinearIssueSheetViewModel> RefusedComment(bool rateLimited)
    {
        var sheet = await _f.Edit.Opened(Token);
        _f.Edit.Server.QueueLinearComment(RouteAnswer.Problem("linear-comment", "unknown"), Refusal(rateLimited));
        sheet.CommentText = Note;
        await sheet.Post(Token);
        await sheet.RetryComment(Token);
        return sheet;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancel_and_retyping_after_a_refused_retry_never_posts_the_reply_under_a_second_client_id(bool rateLimited)
    {
        var thread = await RefusedReply(rateLimited);

        thread.CancelReply();
        thread.StartReply();
        thread.ReplyText = Note;
        await thread.Post(Token);

        _ = Assert.Single(Sent.Select(c => c.ClientId).Distinct(StringComparer.Ordinal));
        Assert.Equal((2, Note, true), (Sent.Count, thread.ReplyText, thread.ShowsReplyBox));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_edit_after_a_refused_retry_is_never_posted_under_the_first_replys_client_id(bool rateLimited)
    {
        var thread = await RefusedReply(rateLimited);

        thread.ReplyText = Edited;
        await thread.Post(Token);

        Assert.Equal([Note, Note], Sent.Select(c => c.Body), StringComparer.Ordinal);
        Assert.False(thread.CanType);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_refused_retry_of_a_reply_keeps_retry_beside_the_refusal_and_the_next_one_posts_it(bool rateLimited)
    {
        var thread = await RefusedReply(rateLimited);
        var refused = (thread.CanRetry, thread.HasReplyError, thread.ReplyStatus);

        await thread.Retry(Token);

        Assert.Equal((true, true, "Linear didn't confirm the reply. Retry?"), refused);
        Assert.Equal((3, 1), (Sent.Count, Sent.Select(c => c.ClientId).Distinct(StringComparer.Ordinal).Count()));
        Assert.Equal(("Replied", false, string.Empty), (thread.ReplyStatus, thread.CanRetry, thread.ReplyText));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Clearing_and_retyping_after_a_refused_retry_never_posts_the_comment_again(bool rateLimited)
    {
        var sheet = await RefusedComment(rateLimited);

        sheet.CommentText = string.Empty;
        sheet.CommentText = Note;
        await sheet.Post(Token);

        Assert.Equal(2, Sent.Count);
        Assert.False(sheet.CanComment);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_edit_after_a_refused_retry_is_never_posted_under_the_first_comments_client_id(bool rateLimited)
    {
        var sheet = await RefusedComment(rateLimited);

        sheet.CommentText = Edited;
        await sheet.Post(Token);

        Assert.Equal([Note, Note], Sent.Select(c => c.Body), StringComparer.Ordinal);
        Assert.False(sheet.CanComment);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_refused_retry_of_a_comment_keeps_retry_beside_the_refusal_and_the_next_one_posts_it(bool rateLimited)
    {
        var sheet = await RefusedComment(rateLimited);
        var refused = (sheet.CanRetryComment, sheet.HasCommentError, sheet.CommentStatus);

        await sheet.RetryComment(Token);

        Assert.Equal((true, true, "Linear didn't confirm the comment. Retry?"), refused);
        Assert.Equal((3, 1), (Sent.Count, Sent.Select(c => c.ClientId).Distinct(StringComparer.Ordinal).Count()));
        Assert.Equal(("Posted", false, string.Empty), (sheet.CommentStatus, sheet.CanRetryComment, sheet.CommentText));
    }
}

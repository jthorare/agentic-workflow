using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Linear;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>
/// The issue sheet's comments as threads (boards spec D5): a first comment with its replies under it, a reply box per thread that posts with the thread's first
/// comment as the parent, and Linear's text drawn plain.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ThreadedCommentPanelTests
{
    private const string Reply = "Then we agree.";

    private readonly ThreadedCommentFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_comments_are_threads_newest_first_with_each_reply_under_its_parent()
    {
        var panel = await _f.Opened(Token);

        Assert.Equal([ThreadedCommentFixture.Sam, ThreadedCommentFixture.Run], panel.Threads.Select(t => t.RootId), StringComparer.Ordinal);
        var sam = _f.Thread(ThreadedCommentFixture.Sam);
        Assert.Equal(("Sam Lee", "Joi Example", "Agreed, midnight UTC."), (sam.Head!.Author, sam.Replies.Single().Author, ThreadedCommentFixture.Text(sam.Replies.Single())));
        Assert.Equal(("Thread by Sam Lee, 1 reply", "Comment by Joi Example"), (sam.Name, _f.Thread(ThreadedCommentFixture.Run).Name));
        Assert.Equal(("Comments (3)", true), (panel.Heading, panel.HasThreads));
    }

    [Fact]
    public async Task An_issue_without_comments_has_no_threads()
    {
        _f.Issue["comments"]!.AsArray().Clear();
        _f.Serve();

        var panel = await _f.Opened(Token);

        Assert.Equal((false, 0), (panel.HasThreads, panel.Threads.Count));
    }

    [Fact]
    public async Task Replies_whose_first_comment_was_not_read_show_as_a_thread_that_says_so_and_reply_to_that_comment()
    {
        const string Older = "00000000-0000-4000-8000-0000000000e9";
        _f.Add("00000000-0000-4000-8000-0000000000f5", Older, "Late answer.", "2025-12-31T23:50:00.0000000Z");
        _f.Serve();
        _ = await _f.Opened(Token);
        var thread = _f.Thread(Older);

        thread.StartReply();
        thread.ReplyText = Reply;
        await thread.Post(Token);

        Assert.Equal((false, "Replies to an earlier comment", "Reply"), (thread.HasHead, thread.EarlierText, thread.ReplyName));
        Assert.Equal(Older, _f.Edit.Server.LinearComments.Single().ParentId);
    }

    [Fact]
    public async Task Reply_opens_the_threads_box_and_asks_for_focus_in_it_and_cancel_closes_it_and_drops_the_text()
    {
        _ = await _f.Opened(Token);
        var thread = _f.Thread(ThreadedCommentFixture.Sam);
        var closed = (thread.ShowsReplyButton, thread.ShowsReplyBox, thread.ReplyName);

        thread.StartReply();
        thread.ReplyText = Reply;
        var open = (thread.ShowsReplyButton, thread.ShowsReplyBox, thread.CanPost);
        thread.CancelReply();

        Assert.Equal((true, false, "Reply to Sam Lee"), closed);
        Assert.Equal((false, true, true), open);
        Assert.Equal((true, false, string.Empty), (thread.ShowsReplyButton, thread.ShowsReplyBox, thread.ReplyText));
        Assert.Equal([(ThreadedCommentFixture.Sam, CommentThreadFocus.ReplyBox), (ThreadedCommentFixture.Sam, CommentThreadFocus.ReplyButton)], _f.Focus);
        Assert.Empty(_f.Edit.Server.LinearComments);
    }

    [Fact]
    public async Task Post_is_off_with_nothing_typed_or_only_spaces()
    {
        _ = await _f.Opened(Token);
        var thread = _f.Thread(ThreadedCommentFixture.Sam);
        thread.StartReply();
        var empty = thread.CanPost;

        thread.ReplyText = " \n ";
        await thread.Post(Token);

        Assert.False(empty);
        Assert.False(thread.CanPost);
        Assert.Empty(_f.Edit.Server.LinearComments);
    }

    [Fact]
    public async Task A_reply_is_posted_to_the_issue_with_the_threads_first_comment_as_its_parent()
    {
        _ = await _f.Opened(Token);
        var thread = _f.Thread(ThreadedCommentFixture.Sam);
        thread.StartReply();
        thread.ReplyText = Reply;

        await thread.Post(Token);

        var sent = Assert.Single(_f.Edit.Server.LinearComments);
        Assert.Equal(("ENG-12", Reply, ThreadedCommentFixture.Sam), (sent.Key, sent.Body, sent.ParentId));
        Assert.False(string.IsNullOrWhiteSpace(sent.ClientId));
    }

    [Fact]
    public async Task A_posted_reply_joins_its_thread_last_closes_the_box_says_replied_and_counts_in_the_sheet()
    {
        var panel = await _f.Opened(Token);
        var thread = _f.Thread(ThreadedCommentFixture.Sam);
        var before = _f.Edit.Sheet.Comments.Count;
        thread.StartReply();
        thread.ReplyText = Reply;

        await thread.Post(Token);

        Assert.Equal(("Agreed, midnight UTC.", "Budget resets at midnight UTC: agreed."), (ThreadedCommentFixture.Text(thread.Replies[0]), ThreadedCommentFixture.Text(thread.Replies[1])));
        Assert.Equal((false, string.Empty, "Replied", "Thread by Sam Lee, 2 replies"), (thread.ShowsReplyBox, thread.ReplyText, thread.ReplyStatus, thread.Name));
        Assert.Equal(("Comments (4)", before + 1, false), (panel.Heading, _f.Edit.Sheet.Comments.Count, _f.Edit.Sheet.HasUnsaved));
        Assert.Equal((ThreadedCommentFixture.Sam, CommentThreadFocus.ReplyButton), _f.Focus[^1]);
        Assert.Same(thread, _f.Thread(ThreadedCommentFixture.Sam));
    }

    [Fact]
    public async Task A_top_level_comment_posted_from_the_sheet_starts_a_new_first_thread()
    {
        var panel = await _f.Opened(Token);
        _f.Edit.Sheet.CommentText = "Budget resets at midnight UTC: agreed.";

        await _f.Edit.Sheet.Post(Token);

        Assert.Equal([ThreadedCommentFixture.Posted, ThreadedCommentFixture.Sam, ThreadedCommentFixture.Run], panel.Threads.Select(t => t.RootId), StringComparer.Ordinal);
        Assert.Null(_f.Edit.Server.LinearComments.Single().ParentId);
    }

    [Fact]
    public async Task A_reply_being_typed_survives_a_re_read_of_the_issue_and_the_new_comments_still_arrive()
    {
        var panel = await _f.Opened(Token);
        var thread = _f.Thread(ThreadedCommentFixture.Sam);
        thread.StartReply();
        thread.ReplyText = Reply;
        var listed = panel.Threads;
        _f.Add("00000000-0000-4000-8000-0000000000f6", ThreadedCommentFixture.Sam, "One more.", "2025-12-31T23:55:00.0000000Z");
        _f.Serve();

        await _f.Edit.Sheet.Refresh(LinearIssueEditFixture.Url, Token);

        Assert.Same(listed, panel.Threads);
        Assert.Same(thread, _f.Thread(ThreadedCommentFixture.Sam));
        Assert.Equal((true, Reply, 2), (thread.ShowsReplyBox, thread.ReplyText, thread.Replies.Count));
    }

    [Fact]
    public async Task The_panel_says_when_it_gets_its_first_thread_and_when_it_loses_the_last()
    {
        var comments = _f.Issue["comments"]!.DeepClone();
        _f.Issue["comments"]!.AsArray().Clear();
        _f.Serve();
        var panel = await _f.Opened(Token);
        var said = new List<bool>();
        panel.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(panel.HasThreads), StringComparison.Ordinal) && (said.Count == 0 || said[^1] != panel.HasThreads))
            {
                said.Add(panel.HasThreads);
            }
        };

        _f.Issue["comments"] = comments;
        _f.Serve();
        await _f.Edit.Sheet.Refresh(LinearIssueEditFixture.Url, Token);
        _f.Edit.Sheet.Show("ENG-31");

        Assert.Equal([true, false], said);
    }

    [Fact]
    public async Task A_typed_reply_counts_as_unsaved_and_discard_drops_it()
    {
        _ = await _f.Opened(Token);
        var sheet = _f.Edit.Sheet;
        var thread = _f.Thread(ThreadedCommentFixture.Sam);
        thread.StartReply();
        thread.ReplyText = Reply;

        var asked = sheet.Leaving();
        var body = sheet.DiscardBody;
        sheet.Discard();

        Assert.True(asked);
        Assert.Equal("Your reply isn't posted yet.", body);
        Assert.Equal((false, string.Empty, false), (sheet.HasUnsaved, thread.ReplyText, thread.ShowsReplyBox));
    }

    [Fact]
    public async Task Another_issue_drops_the_threads_and_their_reply_boxes()
    {
        var panel = await _f.Opened(Token);
        var thread = _f.Thread(ThreadedCommentFixture.Sam);
        thread.StartReply();
        _f.Issue["key"] = "ENG-31";
        _f.Issue["comments"]!.AsArray().Clear();
        _f.Serve();

        await _f.Edit.Sheet.Open(LinearIssueEditFixture.Url, "ENG-31", Token);

        Assert.Empty(panel.Threads);
        Assert.False(_f.Edit.Sheet.HasUnsaved);
    }

    [Fact]
    public async Task An_issue_the_owner_may_not_write_has_no_reply_buttons()
    {
        _f.Issue["write"] = new JsonObject { ["allowed"] = false, ["code"] = "SND-LINEAR-002" };
        _f.Serve();

        var panel = await _f.Opened(Token);
        var thread = _f.Thread(ThreadedCommentFixture.Sam);
        thread.StartReply();

        Assert.Equal((false, false, false), (panel.CanReply, thread.ShowsReplyButton, thread.ShowsReplyBox));
    }
}

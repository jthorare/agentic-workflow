using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Linear;
using Aw.Sindri.Ui.Views.Linear;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>
/// The comment panel as drawn (boards spec D5): a card per thread with its replies inside, a named Reply button per thread, and a reply box that opens with focus, posts on
/// ⌘Enter (Ctrl+Enter elsewhere) and hands focus back to its Reply button.
/// </summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ThreadedCommentPanelViewTests : FrameHost
{
    // Made on first use, inside the UI session: the sheet's view model belongs to the thread that builds it.
    private readonly Lazy<ThreadedCommentFixture> _fixture = new(() => new ThreadedCommentFixture());

    private ThreadedCommentFixture F => _fixture.Value;

    // The panel of ENG-12 (two threads, one reply under Sam's comment) alone in a window.
    private async Task Shown(Func<Window, Task> body)
    {
        var panel = await F.Opened(Token);
        var window = new Window { Width = 520, Height = 720, Content = new ThreadedCommentPanel { DataContext = panel } };
        window.Show();
        try
        {
            Settle(window);
            await body(window);
        }
        finally
        {
            window.Close();
        }
    }

    private static T In<T>(Window window, string name, CommentThreadViewModel thread)
        where T : Control => window.GetVisualDescendants().OfType<T>().First(c => c.Name == name && ReferenceEquals(c.DataContext, thread));

    [Fact]
    public Task Each_thread_is_a_named_card_with_its_replies_inside_and_a_reply_button_named_for_its_author() => OnUi(() => Shown(window =>
    {
        var sam = F.Thread(ThreadedCommentFixture.Sam);

        var cards = window.GetVisualDescendants().OfType<Border>().Where(b => b.Name == "CommentThread").ToList();
        var comments = In<Border>(window, "CommentThread", sam).GetVisualDescendants().OfType<StackPanel>().Count(p => p.Name == "ThreadComment");
        var reply = In<Button>(window, "ThreadReplyButton", sam);

        Assert.Equal(["Thread by Sam Lee, 1 reply", "Comment by Joi Example"], cards.Select(AutomationProperties.GetName), StringComparer.Ordinal);
        Assert.Equal(2, comments);
        Assert.Equal(("Reply to Sam Lee", true, false), (AutomationProperties.GetName(reply), reply.IsEffectivelyVisible, In<TextBox>(window, "ThreadReplyBox", sam).IsEffectivelyVisible));
        return Task.CompletedTask;
    }));

    [Fact]
    public Task Reply_opens_the_threads_box_with_focus_and_command_enter_posts_it_with_the_parent_and_gives_focus_back() => OnUi(() => Shown(async window =>
    {
        var sam = F.Thread(ThreadedCommentFixture.Sam);
        var button = In<Button>(window, "ThreadReplyButton", sam);
        var box = In<TextBox>(window, "ThreadReplyBox", sam);

        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => box.IsEffectivelyVisible && box.IsFocused, "the reply box never took focus");
        sam.ReplyText = "Then we agree.";
        window.KeyPressQwerty(PhysicalKey.Enter, OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control);
        await Until(window, () => F.Edit.Server.LinearComments.Count == 1 && !sam.IsPosting, "the reply was never posted");

        Assert.Equal(("Then we agree.", ThreadedCommentFixture.Sam), (F.Edit.Server.LinearComments[0].Body, F.Edit.Server.LinearComments[0].ParentId));
        await Until(window, () => !box.IsEffectivelyVisible && button.IsFocused, "focus never went back to Reply");
        Assert.Equal(3, In<Border>(window, "CommentThread", sam).GetVisualDescendants().OfType<StackPanel>().Count(p => p.Name == "ThreadComment"));
    }));

    [Fact]
    public Task A_posted_reply_leaves_focus_in_another_threads_box_the_owner_moved_to() => OnUi(() => Shown(async window =>
    {
        var (sam, run) = (F.Thread(ThreadedCommentFixture.Sam), F.Thread(ThreadedCommentFixture.Run));
        var gate = F.Edit.Server.LinearCommentGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        sam.StartReply();
        sam.ReplyText = "Then we agree.";
        var posting = sam.Post(Token);
        run.StartReply();
        await Until(window, () => In<TextBox>(window, "ThreadReplyBox", run).IsFocused, "the second reply box never took focus");

        gate.SetResult();
        await posting;
        Settle(window);

        Assert.Equal("Replied", sam.ReplyStatus);
        Assert.False(In<Button>(window, "ThreadReplyButton", sam).IsFocused, "the posted reply pulled focus to its own Reply button");
        Assert.True(In<TextBox>(window, "ThreadReplyBox", run).IsFocused, "the second reply box lost focus");
    }));

    [Fact]
    public Task A_new_thread_from_a_re_read_leaves_focus_and_text_in_the_box_being_typed_in() => OnUi(() => Shown(async window =>
    {
        var sam = F.Thread(ThreadedCommentFixture.Sam);
        var box = await Typing(window, sam);
        var added = F.Issue["comments"]![0]!.DeepClone();
        (added["id"], added["body"], added["createdAt"]) = ("00000000-0000-4000-8000-0000000000f8", "One more thing.", "2025-12-31T23:55:00.0000000Z");
        F.Issue["comments"]!.AsArray().Insert(0, added);
        F.Serve();

        await F.Edit.Sheet.Refresh(LinearIssueEditFixture.Url, Token);
        Settle(window);

        Assert.Equal(3, F.Edit.Sheet.Threads.Threads.Count);
        Assert.True(In<TextBox>(window, "ThreadReplyBox", sam).IsFocused, "the box being typed in lost focus");
        Assert.Same(box, In<TextBox>(window, "ThreadReplyBox", sam));
        Assert.Equal("Then we agree.", box.Text);
    }));

    // Moving a card rebuilds it, so the card with focus stays and the others move around it.
    [Fact]
    public Task A_re_read_that_puts_the_box_being_typed_in_first_moves_the_other_thread() => OnUi(() => Shown(async window =>
    {
        var run = F.Thread(ThreadedCommentFixture.Run);
        var box = await Typing(window, run);
        F.Issue["comments"]![1]!["createdAt"] = "2025-12-31T23:58:00.0000000Z";
        F.Serve();

        await F.Edit.Sheet.Refresh(LinearIssueEditFixture.Url, Token);
        Settle(window);

        Assert.Equal([ThreadedCommentFixture.Run, ThreadedCommentFixture.Sam], F.Edit.Sheet.Threads.Threads.Select(t => t.RootId), StringComparer.Ordinal);
        Assert.True(In<TextBox>(window, "ThreadReplyBox", run).IsFocused, "the box being typed in lost focus");
        Assert.Same(box, In<TextBox>(window, "ThreadReplyBox", run));
    }));

    [Fact]
    public Task An_unconfirmed_reply_shows_retry_and_discard_with_its_warning_and_discard_gives_focus_back_to_reply() => OnUi(() => Shown(async window =>
    {
        var sam = F.Thread(ThreadedCommentFixture.Sam);
        F.Edit.Server.QueueLinearComment(RouteAnswer.Problem("linear-comment", "unknown"));
        var box = await Typing(window, sam);
        await sam.Post(Token);
        Settle(window);
        var discard = In<Button>(window, "ThreadReplyDiscard", sam);
        var note = In<TextBlock>(window, "ThreadReplyDiscardNote", sam);

        Assert.Equal((true, true, true, false), (In<Button>(window, "ThreadReplyRetry", sam).IsEffectivelyVisible, discard.IsEffectivelyVisible, note.IsEffectivelyVisible, In<Button>(window, "ThreadReplyCancel", sam).IsEffectivelyVisible));
        Assert.Equal(("Discard reply", "Your reply may already be in Linear. Discard only clears it here.", false), (AutomationProperties.GetName(discard), note.Text, box.IsEffectivelyEnabled));

        discard.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => !box.IsEffectivelyVisible && In<Button>(window, "ThreadReplyButton", sam).IsFocused, "focus never went back to Reply");
        _ = Assert.Single(F.Edit.Server.LinearComments);
    }));

    // Opens a thread's reply box, waits until it has focus and types in it.
    private static async Task<TextBox> Typing(Window window, CommentThreadViewModel thread)
    {
        var box = In<TextBox>(window, "ThreadReplyBox", thread);
        thread.StartReply();
        await Until(window, () => box.IsFocused, "the reply box never took focus");
        thread.ReplyText = "Then we agree.";
        Settle(window);
        return box;
    }
}

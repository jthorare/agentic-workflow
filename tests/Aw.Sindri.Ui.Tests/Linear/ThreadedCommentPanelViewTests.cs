using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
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
}

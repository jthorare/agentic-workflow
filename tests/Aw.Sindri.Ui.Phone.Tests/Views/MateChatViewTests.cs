using System.Globalization;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.iOS.Host.Fixtures;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The drawn chat with the Mate (issue 5668): it follows new messages only from the end, and folding the phone loses nothing.</summary>
[Trait("Lane", "integration")]
public sealed class MateChatViewTests
{
    private const double Closed = 381;
    private const double Open = 866;

    [Theory]
    [InlineData(Closed, 312)]
    [InlineData(Open, 600)]
    public Task A_bubble_leaves_room_at_the_side(double width, double most) => OnUi(() =>
    {
        var (window, _) = Show(width, Long(1));

        Assert.All(Bubbles(window), b => Assert.True(b.Bounds.Width <= most, b.Bounds.Width.ToString(CultureInfo.InvariantCulture)));
        window.Close();
    });

    [Fact]
    public Task New_messages_scroll_only_from_the_end() => OnUi(() =>
    {
        var (window, chat) = Show(Closed, [.. Enumerable.Range(1, 12).SelectMany(Long)]);
        var scroll = Scroll(window);
        Assert.True(AtEnd(scroll));

        Add(chat, 13);
        Assert.True(AtEnd(scroll));
        Assert.False(chat.HasNew);

        scroll.Offset = new Vector(0, 100);
        Dispatcher.UIThread.RunJobs();
        Add(chat, 14);

        Assert.Equal((100, true), (scroll.Offset.Y, chat.HasNew));
        window.Close();
    });

    // why: at the end of the chat, following the end would skip the whole rest of the message
    [Fact]
    public Task Show_all_opens_the_message_where_you_read() => OnUi(() =>
    {
        var (window, chat) = Show(Closed, [.. Enumerable.Range(1, 3).SelectMany(Long), new(4, "mate", DateTimeOffset.UnixEpoch, string.Join(' ', Enumerable.Repeat("The checks pass.", 400)))]);
        var scroll = Scroll(window);
        var (place, height) = (scroll.Offset.Y, scroll.Extent.Height);
        var more = window.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && string.Equals(b.Content as string, "Show all", StringComparison.Ordinal));

        ((IInvokeProvider)ControlAutomationPeer.CreatePeerForElement(more)).Invoke();
        Dispatcher.UIThread.RunJobs();

        Assert.True(scroll.Extent.Height > height + 600);
        Assert.Equal(place, scroll.Offset.Y);

        Add(chat, 5);
        Assert.Equal((place, true), (scroll.Offset.Y, chat.HasNew));
        window.Close();
    });

    // why: the note makes its message higher, and a place kept as a share of that height would move
    [Fact]
    public Task A_note_under_a_link_doesnt_move_someone_who_reads_further_up() => OnUi(() =>
    {
        var text = string.Join(' ', Enumerable.Repeat("The checks pass.", 60)) + " file:///Users/dev/shop/build.log";
        var (window, _) = Show(Closed, [.. Long(1), new(2, "mate", DateTimeOffset.UnixEpoch, text), .. Long(3), .. Long(4)]);
        var scroll = Scroll(window);
        var link = window.GetVisualDescendants().OfType<Button>().Single(static b => b.DataContext is CardLink);
        scroll.Offset = new Vector(0, scroll.Offset.Y + link.TranslatePoint(default, scroll)!.Value.Y - 100);
        Dispatcher.UIThread.RunJobs();
        var (place, height) = (link.TranslatePoint(default, scroll)!.Value.Y, scroll.Extent.Height);

        ((IInvokeProvider)ControlAutomationPeer.CreatePeerForElement(link)).Invoke();
        Dispatcher.UIThread.RunJobs();

        Assert.True(scroll.Extent.Height > height);
        Assert.Equal(place, link.TranslatePoint(default, scroll)!.Value.Y, 1.0);
        window.Close();
    });

    // why: a bubble's height changes with its width, so the same offset shows another message
    [Theory]
    [InlineData(Closed, Open)]
    [InlineData(Open, Closed)]
    public Task Folding_keeps_the_message_at_the_top(double before, double after) => OnUi(() =>
    {
        var (window, chat) = Show(before, [.. Enumerable.Range(1, 20).SelectMany(Long)]);
        var scroll = Scroll(window);
        scroll.Offset = new Vector(0, scroll.Extent.Height / 2);
        Dispatcher.UIThread.RunJobs();
        var top = AtTop(window);

        window.Width = after;
        Dispatcher.UIThread.RunJobs();

        Assert.Same(top, AtTop(window));
        Assert.False(chat.HasNew);
        window.Close();
    });

    [Fact]
    public Task An_old_message_that_leaves_doesnt_move_the_one_being_read() => OnUi(() =>
    {
        var (window, chat) = Show(Closed, [.. Enumerable.Range(1, 20).SelectMany(Long)]);
        var scroll = Scroll(window);
        scroll.Offset = new Vector(0, scroll.Extent.Height / 2);
        Dispatcher.UIThread.RunJobs();
        var top = AtTop(window);

        chat.Lines.RemoveAt(0);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(top, AtTop(window));
        Assert.False(chat.HasNew);
        window.Close();
    });

    // why: the phone keeps 100 messages, so the one being read can leave too; the next one takes its place
    [Fact]
    public Task When_the_message_being_read_leaves_the_next_one_stays() => OnUi(() =>
    {
        var (window, chat) = Show(Closed, [.. Enumerable.Range(1, 20).SelectMany(Long)]);
        var scroll = Scroll(window);
        scroll.Offset = new Vector(0, scroll.Extent.Height / 2);
        Dispatcher.UIThread.RunJobs();
        _ = chat.Lines.Remove(AtTop(window)!);   // why: 20 messages fill the screen, so one is at the top
        Dispatcher.UIThread.RunJobs();
        var top = AtTop(window);

        chat.Lines.RemoveAt(0);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(top, AtTop(window));
        window.Close();
    });

    // why: open, the whole chat fits, and being at the end there is not the person's doing
    [Fact]
    public Task Opening_and_closing_again_comes_back_to_the_message() => OnUi(() =>
    {
        var (window, chat) = Show(Closed, [.. Enumerable.Range(1, 6).SelectMany(Long)]);
        window.Height = 480;
        Dispatcher.UIThread.RunJobs();
        var scroll = Scroll(window);
        scroll.Offset = new Vector(0, scroll.Extent.Height - scroll.Viewport.Height - 60);
        Dispatcher.UIThread.RunJobs();
        var (top, place) = (AtTop(window), scroll.Offset.Y);

        (window.Width, window.Height) = (Open, 1200);
        Dispatcher.UIThread.RunJobs();
        Assert.True(scroll.Extent.Height <= scroll.Viewport.Height);
        (window.Width, window.Height) = (Closed, 480);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(top, AtTop(window));
        Assert.InRange(scroll.Offset.Y, place - 1, place + 1);
        Assert.False(chat.HasNew);
        window.Close();
    });

    [Fact]
    public Task A_new_line_is_followed_when_folding_left_the_reader_at_the_end() => OnUi(() =>
    {
        var (window, chat) = Show(Closed, [.. Enumerable.Range(1, 6).SelectMany(Long)]);
        window.Height = 480;
        Dispatcher.UIThread.RunJobs();
        var scroll = Scroll(window);
        scroll.Offset = new Vector(0, scroll.Extent.Height - scroll.Viewport.Height - 60);
        Dispatcher.UIThread.RunJobs();
        window.Height = 600;
        Dispatcher.UIThread.RunJobs();

        Add(chat, 21);

        Assert.True(AtEnd(scroll));
        Assert.False(chat.HasNew);
        window.Close();
    });

    // why: each restart of the Mate writes the same words
    [Fact]
    public Task Two_dividers_with_the_same_words_are_two_places() => OnUi(() =>
    {
        var (window, chat) = Show(Closed, [.. Enumerable.Range(1, 8).SelectMany(Long)]);
        chat.Lines.Insert(2, new ChatDivider(ChatWords.NewConversation));
        var second = new ChatDivider(ChatWords.NewConversation);
        chat.Lines.Insert(6, second);
        Dispatcher.UIThread.RunJobs();
        var scroll = Scroll(window);
        var line = window.GetVisualDescendants().OfType<TextBlock>().Single(t => ReferenceEquals(t.DataContext, second));
        scroll.Offset = new Vector(0, scroll.Offset.Y + line.TranslatePoint(default, scroll)!.Value.Y);
        Dispatcher.UIThread.RunJobs();
        var place = scroll.Offset.Y;

        Add(chat, 21);

        Assert.Equal((place, true), (scroll.Offset.Y, chat.HasNew));
        window.Close();
    });

    [Fact]
    public Task Folding_keeps_the_text_and_the_box() => OnUi(() =>
    {
        var (window, chat) = Show(Open, Long(1));
        var box = window.GetVisualDescendants().OfType<TextBox>().Single();
        Assert.True(box.Focus());
        box.Text = "not yet";

        window.Width = Closed;
        Dispatcher.UIThread.RunJobs();

        Assert.Same(box, window.GetVisualDescendants().OfType<TextBox>().Single());
        Assert.Equal(("not yet", "not yet", true), (box.Text, chat.Draft, box.IsFocused));
        window.Close();
    });

    [Fact]
    public Task Pasted_lines_show_as_the_one_line_that_is_sent() => OnUi(() =>
    {
        var (window, chat) = Show(Closed, Long(1));
        var box = window.GetVisualDescendants().OfType<TextBox>().Single();

        box.Text = "one\ntwo";
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(("one two", "one two"), (box.Text, chat.Draft));
        window.Close();
    });

    // why: iOS closes the keyboard after Done, Go, Send and Search, while the box keeps its focus, so the next tap opens nothing (issue 6137)
    [Fact]
    public Task Return_sends_and_asks_the_keyboard_to_stay() => OnUi(() =>
    {
        var (window, chat) = Show(Closed, Long(1));
        var box = window.GetVisualDescendants().OfType<TextBox>().Single();
        Assert.True(box.Focus());
        window.KeyTextInput("one");
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((string.Empty, string.Empty, true), (box.Text ?? string.Empty, chat.Draft, box.IsFocused));

        window.KeyTextInput("two");
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(("two", "two"), (box.Text, chat.Draft));
        Assert.Equal(TextInputReturnKeyType.Return, TextInputOptions.FromStyledElement(box).ReturnKeyType);
        window.Close();
    });

    private static MateMessageView[] Long(int seq) => [new(seq, seq % 2 == 0 ? "you" : "mate", DateTimeOffset.UnixEpoch, string.Join(' ', Enumerable.Repeat("The checks pass and the change is small.", 8)))];

    private static (Window Window, ChatTalk Chat) Show(double width, MateMessageView[] messages)
    {
        var chat = new ChatTalk(
            (_, _, _) => Task.FromResult<Result<MateMessagesView>>(new MateMessagesView("a", "idle", messages)),
            static (body, _) => Task.FromResult<Result<MateMessageResult>>(new MateMessageResult(body.Id, "delivered")),
            new StillClock(), MateChatWords.Subject);
        chat.Shown(on: true);
        var window = new Window { Width = width, Height = 600, Content = new ChatView { DataContext = chat } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, chat);
    }

    private static void Add(ChatTalk chat, int seq)
    {
        chat.Lines.Add(new ChatBubble(Long(seq)[0], new StillClock()));
        Dispatcher.UIThread.RunJobs();
    }

    private static ScrollViewer Scroll(Window window) => window.GetVisualDescendants().OfType<ScrollViewer>().Single(static s => string.Equals(s.Name, "Scroll", StringComparison.Ordinal));

    private static object? AtTop(Window window) =>
        window.GetVisualDescendants().OfType<StackPanel>().First(p => p.Classes.Contains("message") && p.TranslatePoint(new Point(0, p.Bounds.Height), Scroll(window))!.Value.Y > 0).DataContext;

    private static bool AtEnd(ScrollViewer scroll) => scroll.Offset.Y >= scroll.Extent.Height - scroll.Viewport.Height - 1 && scroll.Offset.Y > 0;

    private static IEnumerable<Border> Bubbles(Window window) => window.GetVisualDescendants().OfType<Border>().Where(static b => b.Classes.Contains("bubble"));

    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(MateChatViewTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);
}

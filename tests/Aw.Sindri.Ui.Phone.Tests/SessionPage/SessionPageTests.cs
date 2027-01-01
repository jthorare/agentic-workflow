using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.SessionPage;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.SessionPage;

/// <summary>The session page on the screen (issue 7040): a fold, the focus and large text.</summary>
[Lane(TestLane.Integration)]
public sealed class SessionPageTests
{
    private const double Closed = 381;
    private const double Opened = 866;

    private readonly FakeSession _computer = new();

    [Fact]
    public Task A_fold_puts_the_terminal_beside_the_chat_and_takes_it_away_again() => OnUi(() =>
    {
        var (window, page, _) = Show(Closed);
        Assert.True(page is { IsWide: false, ShowsTerminal: false });

        window.Width = Opened;
        Dispatcher.UIThread.RunJobs();
        Assert.True(page is { IsWide: true, ShowsChat: true, ShowsTerminal: true });

        window.Width = Closed;
        Dispatcher.UIThread.RunJobs();
        Assert.True(page is { IsWide: false, ShowsChat: true, ShowsTerminal: false });
        window.Close();
    });

    [Fact]
    public Task Closing_the_phone_while_typing_in_the_terminal_keeps_it_and_the_keyboard() => OnUi(() =>
    {
        var (window, page, view) = Show(Opened);
        var box = view.GetVisualDescendants().OfType<TextBox>().Single(static b => b.Parent is Border);
        Assert.True(box.Focus());
        Dispatcher.UIThread.RunJobs();

        window.Width = Closed;
        Dispatcher.UIThread.RunJobs();

        Assert.True(page is { ShowsTerminal: true, ShowsChat: false, OffersChat: true });
        Assert.Equal((true, 1), (box.IsFocused, _computer.Streams));
        window.Close();
    });

    [Fact]
    public Task A_session_that_ends_after_a_fold_leaves_no_dead_terminal_beside_the_chat() => OnUi(() =>
    {
        var (window, page, view) = Show(Opened);
        _ = view.GetVisualDescendants().OfType<TextBox>().Single(static b => b.Parent is Border).Focus();
        Dispatcher.UIThread.RunJobs();
        window.Width = Closed;
        Dispatcher.UIThread.RunJobs();
        window.Width = Opened;
        Dispatcher.UIThread.RunJobs();

        _computer.Now = FakeSession.View("ended", FakeSession.Said(1, "mate", "Ready."));
        page.Reload.Execute(parameter: null);
        Dispatcher.UIThread.RunJobs();

        Assert.True(page is { ShowsChat: true, ShowsTerminal: false });
        Assert.Equal(0, _computer.Streams);

        window.Width = Closed;
        Dispatcher.UIThread.RunJobs();

        Assert.True(page is { ShowsChat: true, ShowsTerminal: false });
        Assert.Equal(0, _computer.Streams);
        window.Close();
    });

    [Fact]
    public Task Closing_the_phone_while_typing_to_the_agent_keeps_the_chat_in_front() => OnUi(() =>
    {
        var (window, page, view) = Show(Closed);
        page.OpenTerminal.Execute(parameter: null);
        window.Width = Opened;
        Dispatcher.UIThread.RunJobs();
        var box = view.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible && b.Parent is not Border);
        Assert.True(box.Focus());
        box.Text = "half a mess";
        Dispatcher.UIThread.RunJobs();

        window.Width = Closed;
        Dispatcher.UIThread.RunJobs();

        Assert.True(page is { ShowsChat: true, ShowsTerminal: false });
        Assert.Equal((true, "half a mess", 0), (box.IsFocused, box.Text, _computer.Streams));
        window.Close();
    });

    [Fact]
    public Task The_focus_in_the_message_box_takes_the_switch_away() => OnUi(() =>
    {
        var (window, page, view) = Show(Closed);

        _ = view.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible).Focus();
        Dispatcher.UIThread.RunJobs();

        Assert.True(page is { IsTyping: true, ShowsSwitch: false });
        window.Close();
    });

    [Fact]
    public Task A_chat_that_arrives_while_you_type_in_the_terminal_waits_behind_its_button() => OnUi(() =>
    {
        _computer.Now = FakeSession.NoChat();
        var page = new SessionTab(new WallTarget("claude-code", "s1"), _computer, _computer.Open, _computer, new FakeTimeProvider(KnownInstants.Epoch));
        page.Shown(on: true);

        page.IsTypingThere = true;
        _computer.Now = FakeSession.View("idle", FakeSession.Said(1, "mate", "Ready."));
        page.Reload.Execute(parameter: null);

        Assert.True(page is { ShowsTerminal: true, ShowsChat: false, OffersChat: true });
    });

    [Fact]
    public Task The_focus_in_the_terminal_keeps_it_when_the_chat_arrives() => OnUi(() =>
    {
        _computer.Now = FakeSession.NoChat();
        var (window, page, view) = Show(Closed);

        _ = view.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible).Focus();
        Dispatcher.UIThread.RunJobs();
        _computer.Now = FakeSession.View("idle", FakeSession.Said(1, "mate", "Ready."));
        page.Reload.Execute(parameter: null);
        Dispatcher.UIThread.RunJobs();

        Assert.True(page is { ShowsTerminal: true, ShowsChat: false, OffersChat: true });
        window.Close();
    });

    [Theory]
    [InlineData(Closed)]
    [InlineData(Opened)]
    public Task At_the_largest_text_the_button_that_takes_a_message_away_is_tall_and_inside(double width) => OnUi(() =>
    {
        _computer.Answer = static _ => new Error("SND-CHAT-004", ErrorKind.Conflict, "the id is too old");
        var (window, page, view) = Show(width);
        window.Resources["Phone.Size.Text"] = 32d;
        page.Chat.Draft = "go on";
        page.Chat.Send.Execute(parameter: null);
        Dispatcher.UIThread.RunJobs();

        var button = view.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && string.Equals(b.Content as string, "Dismiss", StringComparison.Ordinal));
        Assert.True(button.Bounds.Height >= 44 && button.Bounds.Right <= width, button.Bounds.ToString());
        window.Close();
    });

    [Theory]
    [InlineData(Closed)]
    [InlineData(Opened)]
    public Task At_the_largest_text_every_button_is_tall_enough_and_inside_the_page(double width) => OnUi(() =>
    {
        var (window, _, view) = Show(width);
        window.Resources["Phone.Size.Body"] = 34d;
        Dispatcher.UIThread.RunJobs();

        // the chat's buttons and, closed, the one that opens the terminal
        Assert.All(view.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible), b =>
        {
            var right = b.TranslatePoint(new Point(b.Bounds.Width, 0), view)!.Value.X;
            Assert.True(b.Bounds.Height >= 44, b.Bounds.ToString());
            Assert.True(right <= view.Bounds.Width + 0.5, b.Bounds.ToString());
        });
        window.Close();
    });

    private (Window Window, SessionTab Page, SessionPageView View) Show(double width)
    {
        var page = new SessionTab(new WallTarget("claude-code", "s1"), _computer, _computer.Open, _computer, new FakeTimeProvider(KnownInstants.Epoch));
        page.Shown(on: true);
        var view = new SessionPageView { DataContext = page };
        var window = new Window { Width = width, Height = 700, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, page, view);
    }

    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SessionPageTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);
}

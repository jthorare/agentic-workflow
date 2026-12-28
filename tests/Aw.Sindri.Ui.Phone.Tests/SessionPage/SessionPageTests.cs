using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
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

    [Theory]
    [InlineData(Closed)]
    [InlineData(Opened)]
    public Task At_the_largest_text_every_button_is_tall_enough_and_inside_the_page(double width) => OnUi(() =>
    {
        var (window, _, view) = Show(width);
        window.Resources["Phone.Size.Body"] = 34d;
        Dispatcher.UIThread.RunJobs();

        var chat = view.GetVisualDescendants().OfType<ChatView>().Single();
        Assert.All(chat.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible), b =>
        {
            Assert.True(b.Bounds.Height >= 44, b.Bounds.ToString());
            Assert.True(b.Bounds.Width <= chat.Bounds.Width, b.Bounds.ToString());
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

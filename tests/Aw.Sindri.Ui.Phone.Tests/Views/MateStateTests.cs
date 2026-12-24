using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The drawn Mate tab while what the computer says changes (issue 6138): nothing typed is lost, and the page changes once.</summary>
[Trait("Lane", "integration")]
public sealed class MateStateTests
{
    private const string NotRunning = "The Mate isn't running";
    private const string NoChatTitle = "No chat with this Mate";
    private const string Hint = "Start it to chat with it here.";

    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly TaskCompletionSource<Result<MateStatusView>> _start = new();
    private string _state = "running";
    private string? _conversation = "a";
    private MateMessageView[] _messages = [];
    private Error? _readFails;
    private Error? _sendFails;

    [Fact]
    public Task A_chat_that_arrives_brings_the_box_back() => OnUi(() =>
    {
        _conversation = null;
        var (window, tab) = Show();
        WaitForNoChat(tab);
        Assert.Equal((NoChatTitle, false), (Texts(window)[0], HasBox(window)));

        _conversation = "a";
        Read(tab);

        Assert.True(HasBox(window));
        Assert.DoesNotContain(NoChatTitle, Texts(window), StringComparer.Ordinal);
        Assert.Empty(Filled(window));
        window.Close();
    });

    [Fact]
    public Task Typed_text_outlives_a_chat_that_goes_and_comes_back() => OnUi(() =>
    {
        var (window, tab) = Show();
        tab.Chat.Draft = "half a thought";
        _conversation = null;
        WaitForNoChat(tab);
        Assert.False(HasBox(window));

        _conversation = "a";
        Read(tab);

        Assert.Equal("half a thought", Box(window).Text);
        window.Close();
    });

    // why: one lost read says nothing about the chat, and a page that jumps twice moves what a finger is on
    [Fact]
    public Task A_failed_read_keeps_the_page_of_a_Mate_without_chat() => OnUi(() =>
    {
        _conversation = null;
        var (window, tab) = Show();
        WaitForNoChat(tab);

        _readFails = new Error("SND-CLI-001", ErrorKind.Unavailable, "not running");
        Read(tab);

        Assert.Equal((NoChatTitle, false), (Texts(window)[0], HasBox(window)));
        Assert.Equal(["Terminal"], Filled(window), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task A_Mate_that_stops_after_messages_keeps_the_chat_and_fills_Start() => OnUi(() =>
    {
        _messages = [new(1, "mate", KnownInstants.Epoch, "Done.")];
        var (window, tab) = Show();

        Become(tab, "stopped");

        Assert.True(HasBox(window));
        Assert.DoesNotContain(NotRunning, Texts(window), StringComparer.Ordinal);
        Assert.Equal(["Start the Mate"], Filled(window), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task Typed_text_stays_on_the_screen_when_the_Mate_stops() => OnUi(() =>
    {
        var (window, tab) = Show();
        tab.Chat.Draft = "half a thought";

        Become(tab, "stopped");

        Assert.Equal("half a thought", Box(window).Text);
        window.Close();
    });

    [Fact]
    public Task Why_it_was_not_sent_stays_when_the_Mate_stops_and_is_red() => OnUi(() =>
    {
        _sendFails = new Error("SND-MATE-011", ErrorKind.Conflict, "The Mate is busy");
        var (window, tab) = Show();
        tab.Chat.Draft = "go";
        _ = tab.Chat.Send.Run();
        Dispatcher.UIThread.RunJobs();

        Become(tab, "stopped");

        var why = Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && string.Equals(t.Text, "Not sent: The Mate is busy", StringComparison.Ordinal));
        Assert.True(window.TryFindResource("Brush.Error", window.ActualThemeVariant, out var red));
        Assert.Equal(Assert.IsType<ISolidColorBrush>(red, exactMatch: false).Color, Assert.IsType<ISolidColorBrush>(why.Foreground, exactMatch: false).Color);
        Assert.Equal("go", Box(window).Text);
        window.Close();
    });

    [Fact]
    public Task Starting_failing_and_trying_again_each_say_where_it_stands() => OnUi(() =>
    {
        _state = "stopped";
        var (window, tab) = Show();

        tab.Mate.Act.Execute(parameter: null);
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain(Hint, Texts(window), StringComparer.Ordinal);

        _ = tab.Mate.Confirm.Run();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["Starting the Mate…"], Texts(window), StringComparer.Ordinal);

        _start.SetResult(new Error("SND-MATE-002", ErrorKind.Unavailable, "no agent"));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([NotRunning, "Couldn't start the Mate: no agent"], Texts(window), StringComparer.Ordinal);
        Assert.Equal(["Start the Mate"], Filled(window), StringComparer.Ordinal);

        tab.Mate.Act.Execute(parameter: null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["Not now"], Filled(window), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task A_start_that_works_brings_the_chat() => OnUi(() =>
    {
        _state = "stopped";
        var (window, tab) = Show();
        tab.Mate.Act.Execute(parameter: null);
        _ = tab.Mate.Confirm.Run();

        _state = "running";
        _start.SetResult(new MateStatusView("running", "snd-mate"));
        Dispatcher.UIThread.RunJobs();

        Assert.True(HasBox(window));
        Assert.DoesNotContain(NotRunning, Texts(window), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task A_stale_Mate_keeps_the_chat_and_says_what_it_is() => OnUi(() =>
    {
        var (window, tab) = Show();

        Become(tab, "stale");

        Assert.True(HasBox(window));
        Assert.Contains(Texts(window), static t => t.StartsWith("The Mate is left from before", StringComparison.Ordinal));
        Assert.Empty(Filled(window));
        window.Close();
    });

    private (Window Window, MateTab Tab) Show()
    {
        Task<Result<MateStatusView>> Status(CancellationToken _) => Task.FromResult<Result<MateStatusView>>(new MateStatusView(_state, "snd-mate"));
        var tab = new MateTab(
            new PhoneMateViewModel(Status, _ => _start.Task, _ => _start.Task, static _ => throw new NotSupportedException("No test here opens the terminal.")),
            new MateChat(
                (_, _, _) => Task.FromResult(_readFails is { } failed ? failed : (Result<MateMessagesView>)new MateMessagesView(_conversation, "idle", _messages)),
                (body, _) => Task.FromResult(_sendFails is { } refused ? refused : (Result<MateMessageResult>)new MateMessageResult(body.Id, "delivered")),
                _clock));
        var window = new Window { Width = 381, Height = 678, Content = new PhoneMateView { DataContext = tab } };
        window.Show();
        tab.Shown(on: true);
        _ = tab.Reload.Run();
        Dispatcher.UIThread.RunJobs();
        return (window, tab);
    }

    // Reads at once, as the chat does when it comes back on the screen.
    private static void Read(MateTab tab)
    {
        tab.Chat.Shown(on: false);
        tab.Chat.Shown(on: true);
        Dispatcher.UIThread.RunJobs();
    }

    // why: the chat is given some seconds before the tab says there is none
    private void WaitForNoChat(MateTab tab)
    {
        Read(tab);
        _clock.Advance(TimeSpan.FromSeconds(30));
        Read(tab);
    }

    private void Become(MateTab tab, string state)
    {
        _state = state;
        _ = tab.Reload.Run();
        Dispatcher.UIThread.RunJobs();
    }

    // The words outside buttons and the chat's own lines: the title and the sentence, in that order.
    private static List<string> Texts(Window window) =>
        [.. window.GetVisualDescendants().OfType<TextBlock>()
            .Where(static t => t.IsEffectivelyVisible && t.FindAncestorOfType<Button>() is null && t.FindAncestorOfType<MateChatView>() is null && t.Text is { Length: > 0 })
            .Select(static t => t.Text!)];

    private static List<string> Filled(Window window) =>
        [.. window.GetVisualDescendants().OfType<Button>().Where(static b => b is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } && b.Classes.Contains("primary")).Select(static b => b.Content as string ?? string.Empty)];

    private static bool HasBox(Window window) => window.GetVisualDescendants().OfType<TextBox>().Any(static b => b.IsEffectivelyVisible);

    private static TextBox Box(Window window) => Assert.Single(window.GetVisualDescendants().OfType<TextBox>(), static b => b.IsEffectivelyVisible);

    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(MateStateTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);
}

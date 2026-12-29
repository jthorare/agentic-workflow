using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The drawn Mate tab while what the computer says changes (issue 6138): nothing typed is lost, and the page changes once.</summary>
[Trait("Lane", "integration")]
public sealed class MateStateTests
{
    private const string NotRunning = "The Mate isn't running";
    private const string Unknown = "Can't tell if the Mate runs";
    private const string NoChatTitle = "No chat with this Mate";
    private const string Hint = "Start it to chat with it here.";

    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private TaskCompletionSource<Result<MateStatusView>> _start = new();
    private Error? _statusFails;
    private bool _statusHangs;
    private int _starts;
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
        Assert.Equal("half a thought", Box(window).Text);
        Assert.Contains("Chat isn't available for this Mate. Use its terminal.", window.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible).Select(static t => t.Text), StringComparer.Ordinal);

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
    public Task A_start_shows_that_it_goes_on_and_after_half_a_minute_offers_to_try_again() => OnUi(() =>
    {
        _state = "stopped";
        var (window, tab) = Show();
        tab.Mate.Act.Execute(parameter: null);
        _ = tab.Mate.Confirm.Run();
        Dispatcher.UIThread.RunJobs();
        _ = Assert.Single(Loading(window));

        _clock.Advance(TimeSpan.FromSeconds(29));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["Starting the Mate…"], Texts(window), StringComparer.Ordinal);
        Assert.Empty(Filled(window));

        _clock.Advance(TimeSpan.FromSeconds(1));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["Starting the Mate…", "This takes longer than usual."], Texts(window), StringComparer.Ordinal);
        Assert.Equal(["Try again"], Filled(window), StringComparer.Ordinal);

        // why: trying again reads what runs, and offers no second start while the first is open
        Look(window, "Try again");
        Assert.Empty(Loading(window));
        Assert.Equal(["Waiting for your computer", "Your computer hasn't answered yet. It may still be starting the Mate."], Texts(window), StringComparer.Ordinal);
        Assert.Equal(["Check again"], Filled(window), StringComparer.Ordinal);
        Assert.Equal(1, _starts);

        _start.SetResult(new Error("SND-MATE-002", ErrorKind.Unavailable, "no agent"));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([NotRunning, "Couldn't start the Mate: no agent"], Texts(window), StringComparer.Ordinal);
        Assert.Equal(["Start the Mate"], Filled(window), StringComparer.Ordinal);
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

    [Fact]
    public Task A_Sindri_too_old_for_the_Mate_asks_for_an_update() => OnUi(() =>
    {
        _statusFails = new Error("SND-AUTH-002", ErrorKind.Forbidden, "made-up detail");
        var (window, _) = Show();

        Assert.Equal([Unknown, "Update Sindri on the computer to use the Mate from here."], Texts(window), StringComparer.Ordinal);
        window.Close();
    });

    // why: a failed read says nothing about the Mate, so the page offers only to read again
    [Fact]
    public Task A_Mate_that_could_not_be_read_has_a_centred_page_and_Try_again_reads_it() => OnUi(() =>
    {
        _statusFails = new Error("SND-CLI-001", ErrorKind.Unavailable, "not running");
        var (window, _) = Show();
        Assert.Equal([Unknown, "Couldn't read the Mate: not running"], Texts(window), StringComparer.Ordinal);
        Assert.Equal(["Try again"], Filled(window), StringComparer.Ordinal);
        Assert.False(HasBox(window));

        (_statusFails, _state) = (null, "stopped");
        Look(window, "Try again");

        Assert.Equal([NotRunning, Hint], Texts(window), StringComparer.Ordinal);
        Assert.Equal(["Start the Mate"], Filled(window), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task A_start_the_computer_cannot_judge_keeps_the_centred_page_and_Try_again_asks() => OnUi(() =>
    {
        _state = "stopped";
        var (window, tab) = Show();
        tab.Mate.Act.Execute(parameter: null);
        _ = tab.Mate.Confirm.Run();
        _start.SetResult(new Error("SND-MATE-008", ErrorKind.Unavailable, "Rex did not answer"));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([Unknown, "Rex did not answer"], Texts(window), StringComparer.Ordinal);
        Assert.Equal(["Try again"], Filled(window), StringComparer.Ordinal);

        _start = new();
        Tap(window, "Try again");
        Assert.Equal(["Not now"], Filled(window), StringComparer.Ordinal);
        Tap(window, "Start");
        _state = "running";
        _start.SetResult(new MateStatusView("running", "snd-mate"));
        Dispatcher.UIThread.RunJobs();

        Assert.True(HasBox(window));
        Assert.DoesNotContain(Unknown, Texts(window), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task A_failed_read_after_messages_keeps_them_and_fills_Try_again() => OnUi(() =>
    {
        _messages = [new(1, "mate", KnownInstants.Epoch, "Done.")];
        var (window, tab) = Show();
        Become(tab, "stopped");

        _statusFails = new Error("SND-CLI-001", ErrorKind.Unavailable, "not running");
        _ = tab.Reload.Run();
        Dispatcher.UIThread.RunJobs();

        Assert.True(HasBox(window));
        Assert.Equal(["Couldn't read the Mate: not running"], Texts(window), StringComparer.Ordinal);
        Assert.Equal(["Try again"], Filled(window), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task A_first_read_that_has_not_answered_shows_no_page_about_the_Mate() => OnUi(() =>
    {
        _statusHangs = true;

        var (window, _) = Show();

        Assert.DoesNotContain(Unknown, Texts(window), StringComparer.Ordinal);
        Assert.DoesNotContain(NotRunning, Texts(window), StringComparer.Ordinal);
        Assert.Empty(Filled(window));
        window.Close();
    });

    // why: a box that goes while a person types in it takes the keyboard with it
    [Fact]
    public Task A_box_with_the_focus_stays_when_its_last_letter_goes_and_Start_still_takes_the_tap() => OnUi(() =>
    {
        var (window, tab) = Show();
        _ = Box(window).Focus();
        tab.Chat.Draft = "a";
        Become(tab, "stopped");

        tab.Chat.Draft = string.Empty;
        Dispatcher.UIThread.RunJobs();
        Assert.True(HasBox(window));
        Assert.True(Box(window).IsFocused);

        Tap(window, "Start the Mate");

        Assert.Equal(["Not now"], Filled(window), StringComparer.Ordinal);
        Assert.Equal(NotRunning, Texts(window)[0]);
        Assert.False(HasBox(window));
        window.Close();
    });

    [Fact]
    public Task A_restart_gives_a_Mate_without_chat_its_time_again() => OnUi(() =>
    {
        _conversation = null;
        var (window, tab) = Show();
        WaitForNoChat(tab);

        tab.Mate.Act.Execute(parameter: null);
        _ = tab.Mate.Confirm.Run();
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && Equals(b.Content, "Terminal"));

        _start.SetResult(new MateStatusView("running", "snd-mate"));
        Dispatcher.UIThread.RunJobs();

        Assert.DoesNotContain(NoChatTitle, Texts(window), StringComparer.Ordinal);
        Assert.True(HasBox(window));
        WaitForNoChat(tab);
        Assert.Equal(NoChatTitle, Texts(window)[0]);
        window.Close();
    });

    // why: iOS takes a touch away and no release follows, so the page must not wait for one
    [Fact]
    public Task A_cancelled_touch_holds_the_page_no_longer() => OnUi(() =>
    {
        var (window, tab) = Show();
        _ = Box(window).Focus();
        tab.Chat.Draft = "a";
        Become(tab, "stopped");
        tab.Chat.Draft = string.Empty;
        Dispatcher.UIThread.RunJobs();
        IPointer? finger = null;
        window.AddHandler(InputElement.PointerPressedEvent, (_, e) => finger = e.Pointer, RoutingStrategies.Tunnel, handledEventsToo: true);
        var button = Assert.Single(window.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && Equals(b.Content, "Start the Mate"));
        Fingers.Draw(window);
        window.MouseDown(button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        finger!.Capture(control: null);
        _ = window.FocusManager!.Focus(element: null);
        Dispatcher.UIThread.RunJobs();

        Assert.False(tab.IsTyping);
        Assert.False(HasBox(window));
        window.Close();
    });

    // why: the old links still open, so they don't look switched off
    [Fact]
    public Task A_stopped_Mate_dims_its_old_words_and_not_their_links() => OnUi(() =>
    {
        _messages = [new(1, "mate", KnownInstants.Epoch, "See https://example.com/a")];
        var (window, tab) = Show();

        Become(tab, "stopped");

        var link = Assert.Single(window.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && AutomationProperties.GetName(b)?.StartsWith("Open example.com", StringComparison.Ordinal) == true);
        var words = Assert.Single(window.GetVisualDescendants().OfType<SelectableTextBlock>(), static t => t.IsEffectivelyVisible);
        Assert.Equal((1d, 0.5d), (Strength(link), Strength(words)));
        Assert.True(link.IsEffectivelyEnabled);
        window.Close();
    });

    private static double Strength(Visual visual) => visual.GetSelfAndVisualAncestors().Aggregate(1d, static (product, v) => product * v.Opacity);

    // A finger's tap: down and up on the same spot, with the page laid out again in between.
    private static void Tap(Window window, string words)
    {
        var button = Assert.Single(window.GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && Equals(b.Content, words));
        Fingers.Draw(window);
        var spot = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        window.MouseDown(spot, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        window.MouseUp(spot, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    // A tap that only reads: it ends after the time it is shown for.
    private void Look(Window window, string words)
    {
        Tap(window, words);
        _clock.Advance(TimeSpan.FromSeconds(1));
        Dispatcher.UIThread.RunJobs();
    }

    private (Window Window, MateTab Tab) Show()
    {
        Task<Result<MateStatusView>> Status(CancellationToken _)
        {
            if (_statusHangs)
            {
                return new TaskCompletionSource<Result<MateStatusView>>().Task;
            }

            return Task.FromResult(_statusFails is { } failed ? failed : (Result<MateStatusView>)new MateStatusView(_state, "snd-mate"));
        }

        Task<Result<MateStatusView>> Start()
        {
            _starts++;
            return _start.Task;
        }

        var tab = new MateTab(
            new PhoneMateViewModel(Status, _ => Start(), _ => Start(), static _ => throw new NotSupportedException("No test here opens the terminal."), _clock),
            new ChatTalk(
                (_, _, _) => Task.FromResult(_readFails is { } failed ? failed : (Result<MateMessagesView>)new MateMessagesView(_conversation, "idle", _messages)),
                (body, _) => Task.FromResult(_sendFails is { } refused ? refused : (Result<MateMessageResult>)new MateMessageResult(body.Id, "delivered")),
                _clock, MateChatWords.Subject));
        // as HomeView has them: the computer's row, then the tab
        var row = new MateRowView { DataContext = tab };
        DockPanel.SetDock(row, Dock.Top);
        var window = new Window { Width = 381, Height = 678, Content = new DockPanel { Children = { row, new PhoneMateView { DataContext = tab } } } };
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
            .Where(static t => t.IsEffectivelyVisible && t.FindAncestorOfType<Button>() is null && t.FindAncestorOfType<ChatView>() is null && t.Text is { Length: > 0 })
            .Select(static t => t.Text!)];

    private static List<string> Filled(Window window) =>
        [.. window.GetVisualDescendants().OfType<Button>().Where(static b => b is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } && b.Classes.Contains("primary")).Select(static b => b.Content as string ?? string.Empty)];

    private static List<ProgressBar> Loading(Window window) => [.. window.GetVisualDescendants().OfType<ProgressBar>().Where(static b => b is { IsEffectivelyVisible: true, IsIndeterminate: true })];

    private static bool HasBox(Window window) => window.GetVisualDescendants().OfType<TextBox>().Any(static b => b.IsEffectivelyVisible);

    private static TextBox Box(Window window) => Assert.Single(window.GetVisualDescendants().OfType<TextBox>(), static b => b.IsEffectivelyVisible);

    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(MateStateTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);
}

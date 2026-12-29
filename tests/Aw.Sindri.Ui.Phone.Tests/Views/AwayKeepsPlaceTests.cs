using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.ViewModels;

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>
/// An app that left the screen and is not locked keeps its screen built, so a person finds their place again, while the cover, which is what the
/// phone's app switcher photographs, shows nothing of it. A locked app takes the screen away.
/// </summary>
[Trait("Lane", "integration")]
public sealed class AwayKeepsPlaceTests
{
    private const double Closed = 381;
    private const double Open = 866;
    private const string Row = """{"id":"brd_1","name":"Sprint","columns":["To Do","In Progress"],"autoMove":false}""";

    private static readonly TimeSpan _day = TimeSpan.FromDays(1);

    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true));
    private readonly Spy _spy = new();
    private readonly List<FakeWall> _terminals = [];

    [Theory]
    [InlineData(Closed, "Boards")]
    [InlineData(Open, "Boards")]
    [InlineData(Closed, "Needs You")]
    [InlineData(Open, "Needs You")]
    [InlineData(Closed, "Chat")]
    [InlineData(Open, "Chat")]
    public Task The_scroll_place_is_kept_when_the_app_comes_back(double width, string tab) => OnUi(width, async window =>
    {
        Pick(window, tab);
        var list = Longest(window);
        list.Offset = new Vector(0, 200);
        Draw(window);
        var place = list.Offset.Y;
        Assert.True(place > 100, $"nothing to scroll on {tab}: {list.Extent} in {list.Viewport}");

        await _rig.App.Leave();
        Draw(window);
        await _rig.App.Return();
        Draw(window);

        Assert.Same(list, Longest(window));
        Assert.Equal(place, list.Offset.Y);
    });

    [Fact]
    public Task The_open_card_and_both_places_are_kept_side_by_side() => OnUi(Open, async window =>
    {
        // why: the card's sample is short, and fits the whole height of the open phone
        window.Height = 621;
        Pick(window, "Boards");
        Tap(window, Shown<Button>(window).First(static b => b.Classes.Contains("row")));
        var panes = Scrolling(window);
        Assert.True(panes.Count >= 2, "a list and an open card both scroll");
        foreach (var pane in panes)
        {
            pane.Offset = new Vector(0, 60);
        }

        Draw(window);
        var places = panes.Select(static p => p.Offset.Y).ToList();

        await _rig.App.Leave();
        Draw(window);
        await _rig.App.Return();
        Draw(window);

        Assert.Equal(panes, Scrolling(window));
        Assert.Equal(places, panes.Select(static p => p.Offset.Y));
    });

    [Fact]
    public Task Half_typed_text_is_still_there_and_the_keyboard_is_not() => OnUi(Closed, async window =>
    {
        Pick(window, "Chat");
        var box = Assert.Single(Shown<TextBox>(window));
        Assert.True(box.Focus());
        window.KeyTextInput("half a sen");

        await _rig.App.Leave();

        Assert.Null(window.FocusManager.GetFocusedElement());
        await _rig.App.Return();
        Draw(window);
        Assert.Same(box, Assert.Single(Shown<TextBox>(window)));
        Assert.Equal(("half a sen", false), (box.Text, box.IsFocused));
    });

    [Theory]
    [InlineData(Closed)]
    [InlineData(Open)]
    public Task Nothing_under_the_cover_can_be_seen_tapped_focused_typed_into_or_read(double width) => OnUi(width, async window =>
    {
        Pick(window, "Chat");
        var view = (PhoneView)window.Content!;
        var box = Assert.Single(Shown<TextBox>(window));
        view.Fit(new Thickness(0, 0, 85, 20), 270);
        Assert.True(box.Focus());

        var left = _rig.App.Leave();

        // why: at once, before any layout: the phone takes its picture when this returns
        Assert.False(view.Slot.IsVisible);
        Assert.False(box.IsEffectivelyVisible);
        Assert.Null(window.FocusManager.GetFocusedElement());
        await left;
        Draw(window);

        // why: without pixels too, the shade is opaque and keeps no edge free, whatever the insets and the keyboard take
        Assert.Equal(new Rect(0, 0, width, window.Height), view.Shade.Bounds);
        var shade = Assert.IsType<ISolidColorBrush>(view.Shade.Background, exactMatch: false);
        Assert.Equal((255, 1.0, 1.0), (shade.Color.A, shade.Opacity, view.Shade.Opacity));
        Assert.False(box.Focus());
        window.KeyTextInput("typed under the cover");
        window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        Assert.Equal(string.Empty, box.Text ?? string.Empty);
        Assert.False(window.FocusManager.GetFocusedElement() is Visual focused && view.Slot.IsVisualAncestorOf(focused));
        for (var x = 1.0; x < width; x += 20)
        {
            for (var y = 1.0; y < window.Height; y += 20)
            {
                var hit = window.InputHitTest(new Point(x, y)) as Visual;
                Assert.False(hit is not null && view.Slot.IsVisualAncestorOf(hit), string.Create(CultureInfo.InvariantCulture, $"a finger at {x},{y} finds {hit}"));
            }
        }

        var read = Read(ControlAutomationPeer.CreatePeerForElement(window)).ToList();
        Assert.Contains(read, static p => string.Equals(p.GetName(), "S", StringComparison.Ordinal));
        Assert.DoesNotContain(read, p => p is ControlAutomationPeer { Owner: var owner } && view.Slot.IsVisualAncestorOf(owner));
    });

    // why: pop-ups live in layers beside the page, so hiding the page leaves them on the screen
    [Fact]
    public Task A_pop_up_does_not_show_over_the_cover_and_is_closed() => OnUi(Closed, async window =>
    {
        Pick(window, "Chat");
        var box = Assert.Single(Shown<TextBox>(window));
        var words = new TextBlock { Text = "a secret in a pop-up", Width = 200, Height = 80 };
        var flyout = new Flyout { Content = words };
        flyout.ShowAt(box);
        Draw(window);
        Assert.True(words.IsEffectivelyVisible);

        await _rig.App.Leave();
        Draw(window);

        Assert.False(flyout.IsOpen);
        Assert.False(words.IsEffectivelyVisible && TopLevel.GetTopLevel(words) is not null);
        await _rig.App.Return();
        Draw(window);
        Assert.False(flyout.IsOpen);
    });

    // why: a finger that went down before the app left is still timed, and the box it is on is still in the tree
    [Fact]
    public Task A_long_press_that_ends_under_the_cover_opens_no_menu() => OnUi(Closed, async window =>
    {
        Pick(window, "Chat");
        var box = Assert.Single(Shown<TextBox>(window));
        box.Text = "secret";
        Draw(window);
        _ = window.TouchBegin(box.TranslatePoint(new Point(40, box.Bounds.Height / 2), window)!.Value);
        Dispatcher.UIThread.RunJobs();

        await _rig.App.Leave();
        var from = TimeProvider.System.GetTimestamp();
        while (TimeProvider.System.GetElapsedTime(from) < TimeSpan.FromSeconds(2))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), TimeProvider.System, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.Empty(window.OpenedPopups);
    });

    // why: a button that stays in the tree could still take the release of a finger that was on it
    [Fact]
    public Task A_finger_lifted_under_the_cover_presses_nothing() => OnUi(Closed, async window =>
    {
        var pill = Shown<Button>(window).Single(static b => string.Equals(AutomationProperties.GetName(b), "studio-mac, computers", StringComparison.Ordinal));
        var spot = pill.TranslatePoint(new Point(pill.Bounds.Width / 2, pill.Bounds.Height / 2), window)!.Value;
        var finger = window.TouchBegin(spot);
        Dispatcher.UIThread.RunJobs();

        await _rig.App.Leave();
        window.TouchEnd(finger, spot);
        Dispatcher.UIThread.RunJobs();
        await _rig.App.Return();

        _ = Assert.IsType<HomeViewModel>(_rig.App.Screen);
    });

    [Theory]
    [InlineData(Closed, false)]
    [InlineData(Open, false)]
    [InlineData(Closed, true)]
    [InlineData(Open, true)]
    public Task The_first_frame_after_leaving_is_the_cover_alone(double width, bool popUpAndKeyboard) => OnUi(width, async window =>
    {
        Assert.SkipUnless(string.Equals(Environment.GetEnvironmentVariable("AW_UI_FRAMES"), "1", StringComparison.Ordinal), "pixels are drawn only with AW_UI_FRAMES=1");
        Pick(window, "Chat");
        var view = (PhoneView)window.Content!;
        if (popUpAndKeyboard)
        {
            var box = Assert.Single(Shown<TextBox>(window));
            view.Fit(new Thickness(0, 0, 85, 20), 270);
            Assert.True(box.Focus());
            window.KeyTextInput("secret");
            new Flyout { Content = new Border { Width = 200, Height = 200, Background = Brushes.Red } }.ShowAt(box);
        }

        Draw(window);
        var home = Picture(window);

        var left = _rig.App.Leave();
        Draw(window);
        var covered = Picture(window);
        await left;

        // why: the page shown again under the cover changes nothing, so the cover alone would hide it
        view.Slot.IsVisible = true;
        Draw(window);
        var coverOnly = Picture(window);
        Assert.True(((Panel)view.Slot.Parent!).Children.Remove(view.Slot));
        Draw(window);
        var alone = Picture(window);

        Assert.NotEqual(alone, home);
        Assert.Equal(alone, covered);
        Assert.Equal(alone, coverOnly);
    });

    [Theory]
    [InlineData(Closed)]
    [InlineData(Open)]
    public Task Coming_back_into_a_lock_shows_nothing_of_the_screen(double width) => OnUi(width, async window =>
    {
        Pick(window, "Chat");
        var view = (PhoneView)window.Content!;
        await _rig.App.Leave();
        Draw(window);
        _rig.Clock.Advance(_day);

        var back = _rig.App.Return();

        // why: before any layout or frame, the old screen is already gone from the page that is about to show
        Assert.Empty(window.GetVisualDescendants().OfType<HomeView>());
        Assert.True(view.Slot.IsVisible);
        Draw(window);
        _ = Assert.Single(Shown<LockView>(window));
        Assert.Empty(window.GetVisualDescendants().OfType<HomeView>());
        await back;
    });

    [Fact]
    public Task A_screen_locked_while_away_stays_under_the_lock_only() => OnUi(Closed, async window =>
    {
        await _rig.App.Leave();
        _rig.Clock.Advance(_day);
        await _rig.App.Return();
        await _rig.App.Leave();
        Draw(window);

        Assert.Empty(window.GetVisualDescendants().OfType<HomeView>());
    });

    [Fact]
    public Task The_tab_that_shows_stops_while_the_app_is_away_and_starts_again() => OnUi(Closed, async window =>
    {
        Pick(window, "Spy");
        Assert.Equal([true], _spy.Told);

        await _rig.App.Leave();
        var reads = _rig.Sindri.Calls.Count;
        _rig.Clock.Advance(TimeSpan.FromMinutes(1));
        Draw(window);

        Assert.Equal([true, false], _spy.Told);
        Assert.Equal(reads, _rig.Sindri.Calls.Count);
        await _rig.App.Return();
        await _rig.Until(() => _spy.Told.Count == 3, clock: true);
    });

    [Fact]
    public Task A_terminal_closes_when_the_app_leaves_and_opens_again() => OnUi(Closed, async window =>
    {
        Pick(window, "Terminal");
        var first = Assert.Single(_terminals);
        Assert.NotNull(TopLevel.GetTopLevel(first.View));

        await _rig.App.Leave();

        Assert.True(first.Closed);
        Assert.Null(TopLevel.GetTopLevel(first.View));
        await _rig.App.Return();
        await _rig.Until(() => _terminals.Count == 2, clock: true);
    });

    // why: a finger may never be told it lifted, and the list would then stay as it was for good
    [Fact]
    public Task A_finger_that_was_down_on_the_questions_no_longer_holds_them() => OnUi(Closed, async window =>
    {
        Pick(window, "Needs You");
        var tab = Assert.IsType<NeedsYouViewModel>(Assert.Single(Shown<NeedsYouView>(window)).DataContext);
        window.MouseDown(new Point(100, 300), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.True(tab.Hands.Any);

        await _rig.App.Leave();
        Draw(window);

        Assert.False(tab.Hands.Any);
    });

    // why: the form stays built under the cover now, and its password must not stay with it
    [Fact]
    public Task A_kept_form_holds_no_password_when_the_app_comes_back() => OnForm(async (rig, window) =>
    {
        var box = Box(window, "The computer's password");
        Assert.True(box.Focus());

        await rig.App.Leave();
        await rig.App.Return();
        Draw(window);

        Assert.Same(box, Box(window, "The computer's password"));
        Assert.Equal((string.Empty, false, false), (box.Text ?? string.Empty, box.CanUndo, box.IsFocused));
        Assert.Equal("studio-mac.local", Box(window, "Host").Text);
    });

    // why: this form is new, made while the app was away, and it asks for its keyboard as it comes up, as it did before
    [Fact]
    public Task A_sign_in_stopped_by_leaving_comes_back_to_the_password_box() => OnForm(async (rig, window) =>
    {
        await rig.On<ComputerFormViewModel>().Submit.Run();
        _ = await rig.Until<FingerprintViewModel>();
        Draw(window);

        await rig.App.Leave();
        Draw(window);
        Assert.Null(window.FocusManager.GetFocusedElement());
        await rig.App.Return();
        Draw(window);

        Assert.True(Box(window, "The computer's password").IsFocused);
    });

    [Fact]
    public Task Coming_back_to_the_password_form_asks_for_the_keyboard_again() => OnUi(
        async (rig, window) =>
        {
            await rig.Tap();
            Draw(window);
            var box = Box(window, "The computer's password");
            Assert.True(box.IsFocused);

            await rig.App.Leave();
            await rig.App.Return();
            Draw(window);

            Assert.Same(box, Box(window, "The computer's password"));
            Assert.True(box.IsFocused);
        },
        new PhoneRig(new SavedComputer(PhoneRig.Studio)));

    private static TextBox Box(Window window, string name) =>
        Shown<TextBox>(window).Single(b => string.Equals(AutomationProperties.GetName(b), name, StringComparison.Ordinal));

    // The app with no computer yet, on the form that is filled in.
    private static Task<bool> OnForm(Func<PhoneRig, Window, Task> body) => OnUi(
        async (rig, window) =>
        {
            _ = await rig.Form();
            Draw(window);
            await body(rig, window);
        },
        new PhoneRig());

    private static Task<bool> OnUi(Func<PhoneRig, Window, Task> body, PhoneRig rig) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(AwayKeepsPlaceTests).Assembly).Dispatch(
        async () =>
        {
            var window = new Window { Width = Closed, Height = 678, Content = new PhoneView { DataContext = rig.App } };
            window.Show();
            if (rig.App.Screen is LockViewModel locked)
            {
                await locked.Unlock.Run();
            }

            Draw(window);
            try
            {
                await body(rig, window);
            }
            finally
            {
                window.Close();
            }

            return true;
        },
        TestContext.Current.CancellationToken);

    private static IEnumerable<AutomationPeer> Read(AutomationPeer peer) => peer.GetChildren().SelectMany(Read).Prepend(peer);

    private static List<T> Shown<T>(Window window)
        where T : Control => [.. window.GetVisualDescendants().OfType<T>().Where(static c => c.IsEffectivelyVisible)];

    private static List<ScrollViewer> Scrolling(Window window) =>
        [.. Shown<ScrollViewer>(window).Where(static s => s.Extent.Height > s.Viewport.Height + 100 && s.TemplatedParent is not TextBox)];

    private static ScrollViewer Longest(Window window) => Assert.IsType<ScrollViewer>(Scrolling(window).MaxBy(static s => s.Extent.Height));

    private static void Pick(Window window, string tab)
    {
        var home = Assert.IsType<HomeViewModel>(((PhoneViewModel)((PhoneView)window.Content!).DataContext!).Screen);
        home.Tab = tab;
        Draw(window);
    }

    private static void Tap(Window window, Control control)
    {
        Fingers.Draw(window);
        var spot = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(spot, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        window.MouseUp(spot, MouseButton.Left);
        Draw(window);
    }

    private static byte[] Picture(Window window)
    {
        using var frame = window.CaptureRenderedFrame()!;
        using var bytes = new MemoryStream();
        frame.Save(bytes, new PngBitmapEncoderOptions());
        return bytes.ToArray();
    }

    // A hit test and a picture read the last frame drawn, so this waits until what is on the screen now has been drawn.
    private static void Draw(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        var frame = ElementComposition.GetElementVisual(window)!.Compositor.RequestCompositionBatchCommitAsync();
        for (var tick = 0; !frame.Rendered.IsCompleted; tick++)
        {
            Assert.True(tick < 10, "the window's frame was not drawn in 10 ticks of the render timer");
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }
    }

    // The app over a connected computer with long lists: a board, the questions, a chat, and a tab that notes what it is told.
    private Task<bool> OnUi(double width, Func<Window, Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(AwayKeepsPlaceTests).Assembly).Dispatch(
        async () =>
        {
            Fill();
            await _rig.Paired(PhoneRig.Studio);
            var view = new PhoneView { DataContext = _rig.App };
            var window = new Window { Width = width, Height = width < 700 ? 678 : 669, Content = view };
            window.Show();
            if (_rig.App.Screen is LockViewModel locked)
            {
                await locked.Unlock.Run();
            }

            await _rig.Tap();
            await _rig.Until(() => _rig.App.Screen is HomeViewModel { IsLive: true }, clock: true);
            // why: the page takes no touch for a moment after the link came up
            _rig.Clock.Advance(HomeView.TouchHold);
            Draw(window);
            try
            {
                await body(window);
            }
            finally
            {
                window.Close();
            }

            return true;
        },
        TestContext.Current.CancellationToken);

    private void Fill()
    {
        _rig.Sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
        var cards = string.Join(',', Enumerable.Range(1, 30).Select(static i =>
            $$$"""{"card":{"id":"card_{{{i.ToString(CultureInfo.InvariantCulture)}}}","column":"In Progress","title":"Card {{{i.ToString(CultureInfo.InvariantCulture)}}} {{{string.Concat(Enumerable.Repeat("with a long name ", i == 1 ? 60 : 1))}}}","version":1}}"""));
        _rig.Sindri.On("GET /sindri/boards/brd_1", $$$"""{"boards":null,"board":{"board":{{{Row}}},"cards":[{{{cards}}}],"prOnly":[],"leftBehind":0}}""");
        Waits.Decisions(_rig.Sindri, risky: false, [.. Enumerable.Range(1, 20).Select(static i => string.Create(CultureInfo.InvariantCulture, $"DEC-{i}"))]);
        var chat = new ChatTalk(
            (_, _, _) => Task.FromResult<Result<MateMessagesView>>(new MateMessagesView("a", "idle", [.. Enumerable.Range(1, 40).Select(static i => new MateMessageView(i, "mate", DateTimeOffset.UnixEpoch, string.Create(CultureInfo.InvariantCulture, $"message {i}")))])),
            static (sent, _) => Task.FromResult<Result<MateMessageResult>>(new MateMessageResult(sent.Id, "delivered")),
            _rig.Clock, MateChatWords.Subject);
        chat.Shown(on: true);
        _rig.Tabs =
        [
            .. PhoneTabs.All.Where(static t => string.Equals(t.Label, "Boards", StringComparison.Ordinal) || string.Equals(t.Label, "Needs You", StringComparison.Ordinal)),
            new("Chat", _ => new Spy(), () => new Border { Child = new ChatView { DataContext = chat } }, PhoneIcons.Mate),
            new("Spy", _ => _spy, static () => new Border(), PhoneIcons.Usage),
            new("Terminal", _ => new TerminalSheet(Opened), static () => new TerminalSheetView(), PhoneIcons.Usage),
        ];
    }

    private FakeWall Opened()
    {
        var terminal = new FakeWall();
        _terminals.Add(terminal);
        return terminal;
    }

    private sealed class FakeWall : IWallTerminal
    {
        internal bool Closed { get; private set; }

        public Control View { get; } = new Border();

        public void Dispose() => Closed = true;
    }

    private sealed class Spy : ObservableObject, IPhoneTab
    {
        internal List<bool> Told { get; } = [];

        public PhoneCommand Reload { get; } = new(static () => { });

        public void Shown(bool on) => Told.Add(on);
    }
}

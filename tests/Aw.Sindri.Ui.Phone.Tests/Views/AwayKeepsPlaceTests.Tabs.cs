using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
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

public sealed partial class AwayKeepsPlaceTests
{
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

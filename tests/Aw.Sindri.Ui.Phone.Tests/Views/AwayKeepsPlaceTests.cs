using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>
/// An app that left the screen and is not locked keeps its screen built, so a person finds their place again, while the cover, which is what the
/// phone's app switcher photographs, shows nothing of it. A locked app takes the screen away.
/// </summary>
[Trait("Lane", "integration")]
public sealed partial class AwayKeepsPlaceTests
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
}

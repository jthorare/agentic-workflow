using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>
/// The way back to the tabs while the keyboard is up (issue 6138): an iPhone keyboard has no key that hides it, so a touch on anything that is
/// not a button or a box puts it away.
/// </summary>
[Trait("Lane", "integration")]
public sealed class KeyboardAwayTests
{
    private const string Typed = "half a thought";

    public static MatrixTheoryData<string, bool> Spots => new(["empty", "title", "bubble", "empty chat"], [false, true]);

    [Theory]
    [MemberData(nameof(Spots))]
    public Task A_touch_beside_the_controls_puts_the_keyboard_away(string spot, bool open) => OnUi(1, () =>
    {
        var (window, view, box) = Typing("9-mate", open);
        if (string.Equals(spot, "empty chat", StringComparison.Ordinal))
        {
            ((MateTab)window.GetVisualDescendants().OfType<PhoneMateView>().Single().DataContext!).Chat.Lines.Clear();
            Dispatcher.UIThread.RunJobs();
        }

        Touch(window, Spot(window, view, spot));

        Assert.False(box.IsFocused);
        Assert.Equal(Typed, box.Text);
        window.Close();
    });

    [Theory]
    [InlineData("empty", false)]
    [InlineData("empty", true)]
    [InlineData("title", false)]
    [InlineData("title", true)]
    public Task So_it_does_on_Needs_You(string spot, bool open) => OnUi(1, () =>
    {
        var (window, view, box) = Typing("7b-needs-you-choices", open);

        Touch(window, Spot(window, view, spot));

        Assert.False(box.IsFocused);
        Assert.Equal(Typed, box.Text);
        window.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_drag_that_scrolls_keeps_the_keyboard(bool open) => OnUi(1, () =>
    {
        var (window, view, box) = Typing("9k-mate-long-message", open);
        var scroll = view.GetVisualDescendants().OfType<ChatView>().Single().GetVisualDescendants().OfType<ScrollViewer>().First(static s => string.Equals(s.Name, "Scroll", StringComparison.Ordinal));
        Fingers.Draw(window);
        var from = scroll.TranslatePoint(new Point(40, 30), window)!.Value;
        var before = scroll.Offset.Y;
        var found = window.InputHitTest(from) as Visual;
        var moves = new List<double>();
        scroll.ScrollChanged += (_, _) => moves.Add(scroll.Offset.Y);
        // why: only a chat that stands at its newest line, with more than the drag above it, shows what the drag does
        Assert.True(before > 120 && Math.Abs(before - (scroll.Extent.Height - scroll.Viewport.Height)) < 1, Where("before the drag"));

        Fingers.Swipe(window, from, new Vector(0, 120));

        Assert.True(scroll.Offset.Y < before, Where("the chat did not scroll"));
        Assert.True(box.IsFocused);
        Assert.Equal(Typed, box.Text);
        window.Close();

        // why: it failed once on a loaded computer and nothing brings that back (issue 6621), so a failure says what the finger met and what moved
        string Where(string what) => string.Create(
            CultureInfo.InvariantCulture,
            $"{what}: offset {before} before and {scroll.Offset.Y} after, extent {scroll.Extent.Height}, viewport {scroll.Viewport.Height}, the finger at {from} found {found?.ToString() ?? "nothing"} ({(found?.GetSelfAndVisualAncestors().Contains(scroll) == true ? "inside" : "outside")} the chat's scroller), box focused {box.IsFocused}, offsets on the way [{string.Join(' ', moves.Select(static y => y.ToString("0", CultureInfo.InvariantCulture)))}]");
    });

    [Fact]
    public Task A_touch_in_the_box_keeps_the_keyboard() => OnUi(1, () =>
    {
        var (window, _, box) = Typing("9-mate", open: false);

        Touch(window, box.TranslatePoint(new Point(20, box.Bounds.Height / 2), window)!.Value);

        Assert.True(box.IsFocused);
        window.Close();
    });

    [Fact]
    public Task Three_hundred_typed_letters_leave_Send_answer_in_view_at_large_text() => OnUi(1.5, () =>
    {
        var (window, _, box) = Typing("7b-needs-you-choices", open: false);

        box.Text = string.Concat(Enumerable.Repeat("Retry three times and then stop. ", 10));
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();

        var send = Assert.Single(window.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && Equals(b.Content, "Send answer"));
        var top = send.TranslatePoint(default, window)!.Value.Y;
        var list = send.FindAncestorOfType<ScrollViewer>()!;
        Assert.True(top >= list.TranslatePoint(default, window)!.Value.Y && top + send.Bounds.Height <= (678 * 0.6) + 0.5, "Send answer is out of view");
        window.Close();
    });

    // why: the box of another page is no typing of this tab
    [Fact]
    public Task The_Mate_tab_counts_only_a_box_of_its_own() => OnUi(1, () =>
    {
        var home = (ViewModels.HomeViewModel)PhoneFixtures.Make("9-mate");
        var tab = (MateTab)home.Pages.Single(static p => string.Equals(p.Label, "Mate", StringComparison.Ordinal)).Model;
        var other = new TextBox();
        DockPanel.SetDock(other, Dock.Top);
        var mate = new PhoneMateView { DataContext = tab };
        var window = new Window { Width = 381, Height = 678, Content = new DockPanel { Children = { other, mate } } };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.True(other.Focus());
        Touch(window, other.TranslatePoint(new Point(10, 10), window)!.Value);

        Assert.False(tab.IsTyping);
        window.Close();
    });

    // why: the first tap puts the keyboard away and the page moves, so the second tap of a double tap meets something else. It must not send, open
    // or bring the keyboard back. A double tap on the words themselves keeps the keyboard and copies (LargestTextScrollTests).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_double_tap_beside_the_words_puts_the_keyboard_away_and_presses_nothing(bool open) => OnUi(1, () => AsADoubleTap(() =>
    {
        var (window, view, box) = Typing("9-mate", open);
        var spot = Spot(window, view, "bubble");
        var pressed = 0;
        view.AddHandler(Button.ClickEvent, (_, _) => pressed++);
        var presses = Presses(window);

        Touch(window, spot);
        view.Fit(default, 0);
        Dispatcher.UIThread.RunJobs();
        Touch(window, spot);

        if (TooFarApart(presses))
        {
            window.Close();
            return false;
        }

        Assert.Equal((2, false, Typed, 0), (presses[^1].Clicks, box.IsFocused, box.Text, pressed));
        window.Close();
        return true;
    }));

    // why: the first tap closes the keyboard and the page moves down, so the second tap of a double tap can find Send under the finger
    [Fact]
    public Task A_double_tap_never_presses_the_button_that_moved_under_the_finger() => OnUi(1, () => AsADoubleTap(() =>
    {
        var (window, view, box) = Typing("6c-card", open: false);
        var (send, spot) = SendAfterTheKeyboard(window, view);
        var pressed = 0;
        send.Click += (_, _) => pressed++;
        var presses = Presses(window);
        Assert.DoesNotContain(window.GetVisualsAt(spot), static hit => hit.GetSelfAndVisualAncestors().Any(static v => v is Button or TextBox));

        Touch(window, spot);
        view.Fit(default, 0);
        ToTheEnd(window, send);
        Touch(window, spot);

        if (TooFarApart(presses))
        {
            window.Close();
            return false;
        }

        Assert.Equal((2, 0, false, Typed), (presses[^1].Clicks, pressed, box.IsFocused, box.Text));
        window.Close();
        return true;
    }));

    // why: headless stamps each touch with a real clock, and two presses more than 500 ms apart are two single taps, which is not what these
    // tests are about. Only such a pair is made again, on a new window; whatever else it does fails at once.
    private static void AsADoubleTap(Func<bool> attempt)
    {
        for (var turn = 0; !attempt(); turn++)
        {
            Assert.True(turn < 5, "the two taps came more than 500 ms apart every time");
        }
    }

    private static List<(int Clicks, ulong At)> Presses(Window window)
    {
        var presses = new List<(int Clicks, ulong At)>();
        window.AddHandler(InputElement.PointerPressedEvent, (_, e) => presses.Add((e.ClickCount, e.Timestamp)), RoutingStrategies.Tunnel, handledEventsToo: true);
        return presses;
    }

    private static bool TooFarApart(List<(int Clicks, ulong At)> presses) => presses[1].At - presses[0].At > 500;

    [Fact]
    public Task A_quick_single_tap_on_Send_after_the_keyboard_closed_still_sends() => OnUi(1, () =>
    {
        var (window, view, _) = Typing("6c-card", open: false);
        var (send, spot) = SendAfterTheKeyboard(window, view);
        var pressed = 0;
        send.Click += (_, _) => pressed++;

        // beside the controls, far from Send
        Touch(window, new Point(4, spot.Y));
        view.Fit(default, 0);
        ToTheEnd(window, send);
        Touch(window, spot);

        Assert.Equal(1, pressed);
        window.Close();
    });

    // why: the finger that stops a roll is no tap, so the second touch is the one that puts the keyboard away, and the third finds Send
    [Fact]
    public Task Nor_does_a_third_touch_after_one_that_stopped_a_roll() => OnUi(1, () =>
    {
        var (window, view, box) = Typing("6c-card", open: false);
        var (send, spot) = SendAfterTheKeyboard(window, view);
        var pressed = 0;
        send.Click += (_, _) => pressed++;
        var (real, roller) = (CoastGuard.Clock, send.FindAncestorOfType<ScrollContentPresenter>()!);
        CoastGuard.Clock = new FakeTimeProvider();
        try
        {
            var flick = new TimedFinger();
            roller.GestureRecognizers.Add(flick);
            flick.Drag(roller, Enumerable.Range(1, 10).Select(static i => new Point(0, i * 8)));
            ToTheEnd(window, send);
            Assert.DoesNotContain(window.GetVisualsAt(spot), static hit => hit.GetSelfAndVisualAncestors().Any(static v => v is Button or TextBox));

            Touch(window, spot);

            // the list took that one
            Assert.True(box.IsFocused);

            Touch(window, spot);
            view.Fit(default, 0);
            ToTheEnd(window, send);
            Touch(window, spot);

            Assert.Equal((0, false, Typed), (pressed, box.IsFocused, box.Text));
        }
        finally
        {
            CoastGuard.Clock = real;
        }

        window.Close();
    });

    // The card's Send, and where it is once the keyboard has gone; leaves the keyboard up and the card scrolled to its end.
    private static (Button Send, Point Spot) SendAfterTheKeyboard(Window window, PhoneView view)
    {
        var send = Assert.Single(window.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && Equals(b.Content, "Send"));
        view.Fit(default, 0);
        ToTheEnd(window, send);
        var spot = send.TranslatePoint(new Point(send.Bounds.Width / 2, send.Bounds.Height / 2), window)!.Value;
        view.Fit(default, window.Height * 0.4);
        ToTheEnd(window, send);
        Assert.True(spot.Y < window.Height * 0.6, "Send's place is under the keyboard");
        return (send, spot);
    }

    private static void ToTheEnd(Window window, Button send)
    {
        Dispatcher.UIThread.RunJobs();
        send.FindAncestorOfType<ScrollViewer>()!.ScrollToEnd();
        // why: a hit test reads the last frame drawn, which else is one from before the page moved, whenever the render timer last ran (#6621)
        Fingers.Draw(window);
    }

    // The sample app's "Send answer" asks for the owner, as the real one does.
    [Fact]
    public Task The_sample_app_sends_an_answer() => OnUi(1, () =>
    {
        var (window, _, _) = Typing("7b-needs-you-choices", open: false);

        var send = Assert.Single(window.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && Equals(b.Content, "Send answer"));
        send.Command!.Execute(send.CommandParameter);
        Dispatcher.UIThread.RunJobs();

        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && t.Text?.Contains("/answer", StringComparison.Ordinal) == true);
        window.Close();
    });

    private static Point Spot(Window window, PhoneView view, string spot)
    {
        var chat = view.GetVisualDescendants().OfType<ChatView>().SingleOrDefault();
        var title = view.GetVisualDescendants().OfType<TextBlock>().First(static t => t.IsEffectivelyVisible && t.Classes.Contains("phone-title"));
        switch (spot)
        {
            case "title":
                return title.TranslatePoint(new Point(title.Bounds.Width / 2, title.Bounds.Height / 2), window)!.Value;
            case "empty":
                // right of the title, where nothing is
                return title.TranslatePoint(new Point(title.Bounds.Width + 24, title.Bounds.Height / 2), window)!.Value;
            case "bubble":
                var bubble = chat!.GetVisualDescendants().OfType<Border>().Last(static b => b.IsEffectivelyVisible && b.Classes.Contains("bubble"));
                return bubble.TranslatePoint(new Point(4, bubble.Bounds.Height / 2), window)!.Value;
            case "empty chat":
                return chat!.TranslatePoint(new Point(chat!.Bounds.Width / 2, 80), window)!.Value;
            default:
                throw new ArgumentOutOfRangeException(nameof(spot), spot, "no such spot");
        }
    }

    private static void Touch(Window window, Point spot)
    {
        Fingers.Draw(window);
        var finger = window.TouchBegin(spot);
        Dispatcher.UIThread.RunJobs();
        window.TouchEnd(finger, spot);
        Dispatcher.UIThread.RunJobs();
    }

    // A screen with its box focused, typed in, and the keyboard up.
    private static (Window Window, PhoneView View, TextBox Box) Typing(string fixture, bool open)
    {
        var (width, height) = open ? (866.0, 669.0) : (381.0, 678.0);
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(fixture);
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        // why: the open phone shows one card beside the list, and the one with a box may be another
        foreach (var row in window.GetVisualDescendants().OfType<PickList>().SelectMany(static l => l.GetVisualDescendants().OfType<Button>()).ToList())
        {
            if (window.GetVisualDescendants().OfType<TextBox>().Any(static b => b.IsEffectivelyVisible))
            {
                break;
            }

            row.Command!.Execute(row.CommandParameter);
            Dispatcher.UIThread.RunJobs();
        }

        var box = window.GetVisualDescendants().OfType<TextBox>().First(static b => b.IsEffectivelyVisible);
        Assert.True(box.Focus());
        box.Text = Typed;
        view.Fit(default, height * 0.4);
        Dispatcher.UIThread.RunJobs();
        Assert.True(box.IsFocused);
        return (window, view, box);
    }

    private static Task OnUi(double text, Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(KeyboardAwayTests).Assembly).Dispatch(
        () =>
        {
            // why: the session's app is PhoneApp, set by TestAppBuilder
            var resources = Application.Current!.Resources;
            PhoneTextScale.Apply(resources, text);
            try
            {
                body();
            }
            finally
            {
                PhoneTextScale.Apply(resources, 1);
            }
        },
        TestContext.Current.CancellationToken);
}

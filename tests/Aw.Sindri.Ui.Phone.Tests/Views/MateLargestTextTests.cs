using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The Mate tab at iOS's largest text (issue 6240), and at the default one, where nothing moves.</summary>
[Trait("Lane", "integration")]
public sealed class MateLargestTextTests
{
    // iOS's largest text size draws body text at 53 points where the default is 17
    private const double Largest = 53d / 17;
    private const double Keyboard = 0.4;
    private const string HideName = "Hide keyboard";

    public static MatrixTheoryData<string, bool, double> Questions => new(["9b-mate-restart", "9q-mate-start-with-chat"], [false, true], [1, Largest]);

    public static MatrixTheoryData<bool, double> Poses => new([false, true], [1, Largest]);

    public static MatrixTheoryData<string, double> ChatButtons => new(["9-mate", "9f-mate-not-arrived", "9k-mate-long-message"], [1, 1.8, 2.4, Largest]);

    public static MatrixTheoryData<string, double> Titled => new(PhoneFixtures.Names, [1, 1.5, 2.4, Largest]);

    [Theory]
    [MemberData(nameof(Questions))]
    public Task A_question_has_its_yes_and_no_within_reach_with_the_chat_open(string fixture, bool open, double text) => OnUi(text, () =>
    {
        var (window, view) = Open(fixture, open);
        var (yes, no) = fixture.Contains("-start-", StringComparison.Ordinal) ? ("Start", "Not now") : ("Restart", "Keep it");

        foreach (var words in new[] { yes, no })
        {
            var button = Named(window, words);
            button.BringIntoView();
            Draw(window);
            var area = Area(button, window);
            var hit = window.InputHitTest(area.Center) as Visual;
            Assert.True(hit is not null && (hit == button || button.IsVisualAncestorOf(hit)), $"{words} is at {area}, and a finger there finds {hit}");
            Assert.True(area.Top >= 0 && area.Bottom <= Floor(window) + 0.5, string.Create(CultureInfo.InvariantCulture, $"{words} is at {area}, and the page ends at {Floor(window)}"));
        }

        if (text <= 1)
        {
            AssertFitsWithTheChatUnder(view, window, no);
        }

        window.Close();
    });

    [Theory]
    [MemberData(nameof(Poses))]
    public Task Check_again_keeps_the_place_on_the_page(bool open, double text) => OnUi(text, () =>
    {
        using var shown = Waiting(open);
        var side = Head(shown.View);
        side.Offset = new Vector(0, Math.Max(0, side.Extent.Height - side.Viewport.Height));
        Dispatcher.UIThread.RunJobs();
        var button = Named(shown.Window, "Check again");
        var before = Area(button, shown.Window).Top;

        shown.Hold();
        Tap(shown.Window, button);
        Assert.Equal("Checking…", button.Content as string);
        AssertInReach(button, shown.Window);
        shown.Answer();

        Assert.Equal("Check again", button.Content as string);
        AssertInReach(button, shown.Window);
        // why: only a page that scrolls has a place to lose; at the default size nothing is held still. An answer shorter than what it replaces
        // leaves less to scroll, and then the page stays at its end.
        var top = Area(button, shown.Window).Top;
        Assert.True(text <= 1 || Math.Abs(top - before) <= 1 || side.Offset.Y >= side.Extent.Height - side.Viewport.Height - 0.5, string.Create(CultureInfo.InvariantCulture, $"the button was at {before} and is at {top}, the page at {side.Offset.Y} of {side.Extent.Height - side.Viewport.Height}"));
    });

    [Theory]
    [MemberData(nameof(Poses))]
    public Task The_hint_in_the_empty_box_stays_whole(bool open, double text) => OnUi(text, () =>
    {
        var (window, _) = Open("9-mate", open);
        AssertHint(window, open, text);
        if (open)
        {
            // why: beside the terminal the chat has half the width
            var terminal = Named(window, "Terminal");
            Tap(window, terminal);
            AssertHint(window, open: false, text);
        }

        window.Close();
    });

    [Theory]
    [InlineData("9-mate", 1)]
    [InlineData("9-mate", Largest)]
    [InlineData("9d-mate-working", Largest)]
    [InlineData("9e-mate-asks", Largest)]
    [InlineData("9j-mate-command", Largest)]
    public Task Send_stays_above_the_keyboard(string fixture, double text) => OnUi(text, () =>
    {
        var (window, view) = Open(fixture, open: false);
        var box = Box(window);
        Assert.True(box.Focus());
        box.Text = "Check the pull request for the shop and tell me first when it is more than the format.";
        Keys(view, open: true);

        var send = Named(window, "Send");
        Assert.True(Area(send, window).Bottom <= (678 * (1 - Keyboard)) + 0.5 && send.Bounds.Height >= 44, $"Send is at {Area(send, window)}");
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Poses))]
    public Task The_empty_box_shows_its_whole_hint_above_the_keyboard(bool open, double text) => OnUi(text, () =>
    {
        var (window, view) = Open("9-mate", open);
        var box = Box(window);
        Assert.True(box.Focus());
        Keys(view, open: true);

        AssertHint(window, open, text);
        Assert.True(Area(Named(window, "Send"), window).Bottom <= (window.Height * (1 - Keyboard)) + 0.5, "Send is under the keyboard");
        if (text <= 1)
        {
            // why: at the default size the computer and the Mate's buttons stay while somebody types
            _ = Named(window, "Terminal");
        }

        Keys(view, open: false);
        _ = Named(window, "Terminal");
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Titled))]
    public Task No_title_breaks_inside_a_word(string fixture, double text) => OnUi(text, () =>
    {
        var (window, _) = Open(fixture, open: false);

        foreach (var title in window.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text) && (t.Classes.Contains("phone-large") || t.Classes.Contains("phone-heading"))))
        {
            if (title.FontSize > LeastSize(text))
            {
                Whole(title.Text!, title.TextLayout.TextLines);
            }

            Tidy(title.Text!, title.TextLayout.TextLines);
            Assert.True(title.TextLayout.Width <= title.Bounds.Width + 0.5, $"'{title.Text}' is cut at the side");
        }

        window.Close();
    });

    [Theory]
    [InlineData(3.01)]
    [InlineData(Largest)]
    public Task Connecting_keeps_its_dots_on_the_line_of_its_word(double text) => OnUi(text, () =>
    {
        var (window, _) = Open("4-connecting", open: false);

        var title = window.GetVisualDescendants().OfType<TitleText>().Single(static t => t.IsEffectivelyVisible && string.Equals(t.Text, "Connecting\u2026", StringComparison.Ordinal));

        Tidy(title.Text!, title.TextLayout.TextLines);
        window.Close();
    });

    [Fact]
    public Task The_button_that_is_looking_keeps_readable_words() => OnUi(1, () =>
    {
        var (window, view) = Open("9r-mate-checking", open: false);

        var button = Named(window, "Checking…");

        Assert.False(button.IsEffectivelyEnabled);
        Assert.Equal(1, button.Opacity);
        Assert.True(view.TryFindResource("Brush.InkTertiary", view.ActualThemeVariant, out var ink));
        Assert.Equal(Colour(ink as IBrush), Colour(button.GetVisualDescendants().OfType<ContentPresenter>().First().Foreground));
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Poses))]
    public Task A_screen_reader_finds_a_way_to_close_the_keyboard(bool open, double text) => OnUi(text, () =>
    {
        var (window, view) = Open("9-mate", open);
        var box = Box(window);
        var closed = Area(box, window);
        Assert.Empty(Hiders(window));

        Assert.True(box.Focus());
        Keys(view, open: true);

        var hide = Assert.Single(Hiders(window));
        var area = Area(hide, window);
        Assert.True(area is { Width: >= 44, Height: >= 44 } && area.Top >= 0 && area.Right <= window.Width, $"it is at {area}");
        var title = window.GetVisualDescendants().OfType<TextBlock>().Single(static t => t.IsEffectivelyVisible && t.Classes.Contains("phone-title"));
        Assert.False(area.Intersects(Area(title, window)), $"it is at {area}, on the title at {Area(title, window)}");

        Tap(window, hide);
        Assert.False(box.IsFocused);
        Keys(view, open: false);
        Assert.Empty(Hiders(window));
        Assert.Equal(closed, Area(box, window));
        window.Close();
    });

    [Theory]
    [MemberData(nameof(ChatButtons))]
    public Task A_button_in_the_chat_stays_under_the_finger_with_the_keyboard_up(string fixture, double text) => OnUi(text, () =>
    {
        var (window, view) = Open(fixture, open: false);
        Assert.True(Box(window).Focus());
        Keys(view, open: true);

        AssertPressClicks(window, ChatButton(window, fixture));
        window.Close();
    });

    [Theory]
    [InlineData("9-mate")]
    [InlineData("9f-mate-not-arrived")]
    [InlineData("9k-mate-long-message")]
    public Task A_button_in_the_chat_clicks_at_the_largest_text_with_no_keyboard(string fixture) => OnUi(Largest, () =>
    {
        var (window, _) = Open(fixture, open: false);

        AssertPressClicks(window, ChatButton(window, fixture));
        window.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task The_page_lets_go_of_a_touch_that_ends_without_a_release(bool gone) => OnUi(Largest, () =>
    {
        var (window, view) = Open("9-mate", open: false);
        Assert.True(Box(window).Focus());
        Keys(view, open: true);
        var button = ChatButton(window, "9-mate");
        var spot = Spot(window, button);
        IPointer? finger = null;
        window.AddHandler(InputElement.PointerPressedEvent, (_, e) => finger = e.Pointer, RoutingStrategies.Tunnel);

        window.MouseDown(spot, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("cramped", view.Classes, StringComparer.Ordinal);

        if (gone)
        {
            button.IsVisible = false;
        }
        else
        {
            finger!.Capture(control: null);
        }

        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();

        Assert.DoesNotContain("cramped", view.Classes, StringComparer.Ordinal);
        window.Close();
    });

    [Theory]
    [InlineData(1, Largest)]
    [InlineData(Largest, 1)]
    public Task A_new_text_size_under_the_keyboard_makes_or_takes_the_room(double from, double to) => OnUi(from, () =>
    {
        var (window, view) = Open("9-mate", open: false);
        Assert.True(Box(window).Focus());
        Keys(view, open: true);
        Assert.Equal(from > 1, view.Classes.Contains("cramped"));

        PhoneTextScale.Apply(Application.Current!.Resources, to);
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(to > 1, view.Classes.Contains("cramped"));
        window.Close();
    });

    [Theory]
    [InlineData("Joris-Werkstation-Kantoor-Verdieping-2.internal.example.com refused the connection", 1)]
    [InlineData("Joris-Werkstation-Kantoor-Verdieping-2.internal.example.com refused the connection", Largest)]
    [InlineData("joris-macbook-pro-16.local", 1)]
    [InlineData("joris-macbook-pro-16.local", Largest)]
    public Task A_title_with_a_long_name_stays_as_large_as_the_smaller_text(string words, double text) => OnUi(text, () =>
    {
        var title = new TitleText { Text = words, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16) };
        title.Classes.Add("phone-heading");
        var window = new Window { Width = 381, Height = 678, Content = new StackPanel { Children = { title } } };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.True(title.FontSize >= LeastSize(text), string.Create(CultureInfo.InvariantCulture, $"the title is {title.FontSize} points, the smaller text {LeastSize(text)}"));
        if (title.FontSize > LeastSize(text))
        {
            Whole(words, title.TextLayout.TextLines);
        }

        Tidy(words, title.TextLayout.TextLines);

        window.Close();
    });

    // why: at the default size the question fits, so nothing scrolls and the chat still shows under it. The message box makes way (issue 6309).
    private static void AssertFitsWithTheChatUnder(PhoneView view, Window window, string no)
    {
        var side = Head(view);
        Assert.True(side.Extent.Height <= side.Viewport.Height + 0.5 && side.Offset.Y == 0, $"the head scrolls: {side.Extent} in {side.Viewport}");
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBox>(), static b => b.IsEffectivelyVisible && string.Equals(AutomationProperties.GetName(b), "Message Mate", StringComparison.Ordinal));
        var chat = view.GetVisualDescendants().OfType<ContentControl>().Single(static c => c.IsEffectivelyVisible && string.Equals(c.Name, "Chat", StringComparison.Ordinal));
        Assert.True(chat.Bounds.Height > 0 && Area(Named(window, no), window).Bottom <= Area(chat, window).Top, $"{no} is at {Area(Named(window, no), window)}, and the chat at {Area(chat, window)}");
    }

    // PhoneTextScale's smaller text is 16 points at the default text size, and no title shrinks below it
    private static double LeastSize(double text) => 16 * text;

    private static Button ChatButton(Window window, string fixture)
    {
        var shown = window.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible);
        return fixture switch
        {
            "9-mate" => shown.Last(static b => b.DataContext is CardLink),
            "9f-mate-not-arrived" => shown.Last(static b => string.Equals(b.Content as string, "Try again", StringComparison.Ordinal)),
            _ => shown.Last(static b => string.Equals(b.Content as string, "Show all", StringComparison.Ordinal)),
        };
    }

    private static Point Spot(Window window, Button button)
    {
        var page = button.FindAncestorOfType<ScrollViewer>()!;
        button.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        // why: as somebody reading further up has it, where the chat holds the line at its top still, not its end
        page.Offset = new Vector(page.Offset.X, Math.Max(0, page.Offset.Y + Area(button, window).Top - Area(page, window).Top));
        Draw(window);

        var area = Area(button, window);
        // why: a large button may be taller than what shows of the chat, so the finger takes the part that shows
        var seen = area.Intersect(Area(page, window));
        var spot = seen.Center;
        var hit = window.InputHitTest(spot) as Visual;
        Assert.True(seen.Height > 0 && hit is not null && (hit == button || button.IsVisualAncestorOf(hit)), $"the button is at {area}, showing {seen}, and a finger there finds {hit} in {string.Join(" < ", hit?.GetVisualAncestors().Take(8).Select(static v => v.ToString()) ?? [])}");
        return spot;
    }

    private static void AssertPressClicks(Window window, Button button)
    {
        var clicked = false;
        button.AddHandler(Button.ClickEvent, (_, _) => clicked = true);
        var spot = Spot(window, button);
        var before = Area(button, window);

        window.MouseDown(spot, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        // why: a pressed button draws itself a little smaller, so its corner moves under a point
        var held = Area(button, window);
        Assert.True(Math.Abs(held.Top - before.Top) <= 1 && Math.Abs(held.Left - before.Left) <= 1, $"the button was at {before}, and under the finger it is at {held}");

        window.MouseUp(spot, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.True(clicked, "the button was not clicked");
    }

    private static void AssertHint(Window window, bool open, double text)
    {
        var box = Box(window);
        var send = Named(window, "Send");
        var hint = Assert.Single(box.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && t.Bounds.Width > 0 && string.Equals(t.Text, "Message Mate", StringComparison.Ordinal));
        Whole(hint.Text!, hint.TextLayout.TextLines);
        var (at, within) = (Area(hint, window), Area(box, window));
        Assert.True(at.Bottom <= within.Bottom + 0.5 && hint.TextLayout.Width <= hint.Bounds.Width + 0.5, $"the hint is at {at}, the box at {within}");
        var side = box.GetVisualDescendants().OfType<ScrollViewer>().First();
        Assert.True(side.Extent.Height <= side.Viewport.Height + 0.5, $"the empty box scrolls: {side.Extent} in {side.Viewport}");
        var button = Area(send, window);
        if (text <= 1)
        {
            // why: at the default size Send stays beside the box, 8 points from it
            Assert.Equal(within.Right + 8, button.Left, 0.5);
            Assert.Equal(within.Bottom, button.Bottom, 0.5);
        }
        else if (!open)
        {
            Assert.True(button.Top >= within.Bottom, $"Send is at {button}, the box at {within}");
            Assert.Equal(box.FindAncestorOfType<MateChatView>()!.Bounds.Width - 32, within.Width, 0.5);
        }
    }

    private static void AssertInReach(Button button, Window window)
    {
        var area = Area(button, window);
        var page = button.FindAncestorOfType<ScrollViewer>()!;
        var whole = Area(page, window);
        Assert.True(button.IsEffectivelyVisible && area.Top >= whole.Top - 0.5 && area.Bottom <= whole.Bottom + 0.5, $"the button is at {area}, the page at {whole}");
    }

    private static void Tidy(string text, IReadOnlyList<TextLine> lines)
    {
        foreach (var line in lines)
        {
            var words = text.Substring(line.FirstTextSourceIndex, Math.Min(line.Length, text.Length - line.FirstTextSourceIndex)).Trim();
            Assert.True(words.Length == 0 || (words.Any(char.IsLetterOrDigit) && words[0] != '-'), $"'{text}' has a line that is '{words}'");
        }
    }

    private static void Whole(string text, IReadOnlyList<TextLine> lines)
    {
        foreach (var line in lines.SkipLast(1))
        {
            var end = line.FirstTextSourceIndex + line.Length;
            Assert.True(end >= text.Length || char.IsWhiteSpace(text[end - 1]) || char.IsWhiteSpace(text[end]) || text[end - 1] is '-' or '/', $"'{text}' breaks after '{text[..end]}'");
        }
    }

    private static uint Colour(IBrush? brush) => Assert.IsType<ISolidColorBrush>(brush, exactMatch: false).Color.ToUInt32();

    private static ScrollViewer Head(PhoneView view) => view.GetVisualDescendants().OfType<ScrollViewer>().Single(static s => s.Classes.Contains("head"));

    private static TextBox Box(Window window) => window.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible && string.Equals(AutomationProperties.GetName(b), "Message Mate", StringComparison.Ordinal));

    private static Button Named(Window window, string words)
    {
        var shown = window.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible).ToList();
        var found = shown.Where(b => string.Equals(b.Content as string, words, StringComparison.Ordinal)).ToList();
        Assert.True(found.Count == 1, $"{found.Count} buttons say '{words}', among: {string.Join(" | ", shown.Select(static b => b.Content as string))}");
        return found[0];
    }

    private static IEnumerable<Button> Hiders(Window window) => window.GetVisualDescendants().OfType<Button>()
        .Where(static b => b.IsEffectivelyVisible && string.Equals(ControlAutomationPeer.CreatePeerForElement(b).GetName(), HideName, StringComparison.Ordinal));

    // Where the page stops: the top of the tab bar, or of the window when there is none.
    private static double Floor(Window window) => window.GetVisualDescendants().OfType<Border>()
        .Where(static b => b.IsEffectivelyVisible && b.Classes.Contains("tab-bar")).Select(b => Area(b, window).Top).DefaultIfEmpty(window.Height).First();

    private static Rect Area(Control control, Window window) => new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

    private static void Tap(Window window, Control control)
    {
        Draw(window);
        var spot = Area(control, window).Center;
        window.MouseDown(spot, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        window.MouseUp(spot, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    // A hit test, a press and a release read the last frame drawn. One tick may draw a frame that was already waiting, from before the last
    // layout or scroll, so this waits until what is on the screen now has been drawn.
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

    // What iOS does: it says where its keyboard is, and PhoneView fits the page to it.
    private static void Keys(PhoneView view, bool open)
    {
        view.Fit(default, open ? view.Bounds.Height * Keyboard : 0);
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
    }

    private static (Window Window, PhoneView View) Open(string fixture, bool open)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(fixture);
        var (width, height) = open ? (866.0, 669.0) : (381.0, 678.0);
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, view);
    }

    // The app's own screen with the Mate tab's model swapped for one on a clock the test moves: a start that hangs, given up on.
    private static Held Waiting(bool open)
    {
        var (window, view) = Open("9h-mate-stopped", open);
        var held = new Held(window, view);
        held.Start();
        return held;
    }

    private static Task OnUi(double text, Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(MateLargestTextTests).Assembly).Dispatch(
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

    private sealed class Held(Window window, PhoneView view) : IDisposable
    {
        private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
        private TaskCompletionSource<Result<MateStatusView>>? _read;
        private MateTab? _tab;

        internal Window Window { get; } = window;

        internal PhoneView View { get; } = view;

        public void Dispose()
        {
            _tab?.Dispose();
            Window.Close();
        }

        internal void Hold() => _read = new TaskCompletionSource<Result<MateStatusView>>();

        internal void Answer()
        {
            _read!.SetResult(SindriUiErrors.Unreachable.With("the link dropped"));
            Dispatcher.UIThread.RunJobs();
            _clock.Advance(TimeSpan.FromSeconds(1));
            Dispatcher.UIThread.RunJobs();
            Dispatcher.UIThread.RunJobs();
        }

        internal void Start()
        {
            var tab = _tab = new MateTab(
                new PhoneMateViewModel(
                    _ => _read?.Task ?? Task.FromResult<Result<MateStatusView>>(new MateStatusView("stopped", "snd-mate")),
                    static _ => new TaskCompletionSource<Result<MateStatusView>>().Task,
                    static _ => new TaskCompletionSource<Result<MateStatusView>>().Task,
                    static _ => throw new NotSupportedException("No test here opens the terminal."),
                    _clock),
                new MateChat(
                    static (_, _, _) => Task.FromResult<Result<MateMessagesView>>(new MateMessagesView(Conversation: null, "idle", [])),
                    static (body, _) => Task.FromResult<Result<MateMessageResult>>(new MateMessageResult(body.Id, "delivered")),
                    _clock));
            View.GetVisualDescendants().OfType<PhoneMateView>().Single().DataContext = tab;
            tab.Shown(on: true);
            _ = tab.Reload.Run();
            Dispatcher.UIThread.RunJobs();
            tab.Mate.Act.Execute(parameter: null);
            tab.Mate.Confirm.Execute(parameter: null);
            _clock.Advance(TimeSpan.FromSeconds(30));
            Dispatcher.UIThread.RunJobs();
            tab.Mate.Act.Execute(parameter: null);
            Dispatcher.UIThread.RunJobs();
            _clock.Advance(TimeSpan.FromSeconds(1));
            Dispatcher.UIThread.RunJobs();
        }
    }
}

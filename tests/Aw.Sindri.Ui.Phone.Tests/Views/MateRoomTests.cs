using System.Globalization;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The room on the closed phone (issue 6138): no tab bar over the keyboard, the Mate's buttons beside the computer, and the answer's button in view.</summary>
[Trait("Lane", "integration")]
public sealed class MateRoomTests
{
    private const double Keyboard = 0.4;

    [Theory]
    [InlineData(381, 678)]
    [InlineData(866, 669)]
    public Task The_tab_bar_and_its_badge_go_while_the_keyboard_is_open(double width, double height) => OnUi(1, () =>
    {
        var (window, view) = Open("7-needs-you", width, height);
        Assert.Equal(["1"], Badges(window), StringComparer.Ordinal);

        Keys(view, height, open: true);
        Assert.Empty(Tabs(window));
        Assert.Empty(Badges(window));

        Keys(view, height, open: false);
        Assert.Equal(5, Tabs(window).Count);
        Assert.Equal(["1"], Badges(window), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task Folding_and_unfolding_with_the_keyboard_open_keeps_the_tab_bar_right() => OnUi(1, () =>
    {
        var (window, view) = Open("7-needs-you", 381, 678);
        Keys(view, 678, open: true);

        foreach (var (width, height) in new[] { (866.0, 669.0), (381.0, 678.0) })
        {
            (window.Width, window.Height) = (width, height);
            Dispatcher.UIThread.RunJobs();
            // why: iOS says where its keyboard is again after a fold
            Keys(view, height, open: true);
            Assert.Empty(Tabs(window));
        }

        (window.Width, window.Height) = (866, 669);
        Dispatcher.UIThread.RunJobs();
        Keys(view, 669, open: false);
        Assert.Equal(5, Tabs(window).Count);
        window.Close();
    });

    // why: iOS takes a touch away, for a system gesture or a call, and no release follows
    [Fact]
    public Task A_touch_that_iOS_cancels_leaves_the_tab_bar_right() => OnUi(1, () =>
    {
        var (window, view) = Open("7-needs-you", 381, 678);
        Keys(view, 678, open: true);
        IPointer? finger = null;
        window.AddHandler(InputElement.PointerPressedEvent, (_, e) => finger = e.Pointer, RoutingStrategies.Tunnel, handledEventsToo: true);
        window.MouseDown(new Point(190, 100), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        finger!.Capture(control: null);
        Keys(view, 678, open: false);

        Assert.Equal(5, Tabs(window).Count);
        window.Close();
    });

    [Theory]
    [InlineData(381, 678, 1)]
    [InlineData(381, 678, 1.5)]
    [InlineData(866, 669, 1)]
    [InlineData(866, 669, 1.5)]
    public Task Terminal_and_Restart_stand_in_the_computers_row_or_under_the_title(double width, double height, double text) => OnUi(text, () =>
    {
        var (window, _) = Open("9-mate", width, height);
        var pill = Assert.Single(Buttons(window), static b => b.Classes.Contains("pill"));
        var buttons = Buttons(window).Where(static b => string.Equals(b.Content as string, "Terminal", StringComparison.Ordinal) || string.Equals(b.Content as string, "Restart", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, buttons.Count);

        var chip = Area(pill, window);
        var under = width < 400;   // why: the title, the computer and both buttons do not fit one row of the closed phone
        Assert.All(buttons, b =>
        {
            var area = Area(b, window);
            Assert.True(under ? area.Top >= chip.Bottom : Math.Abs(area.Center.Y - chip.Center.Y) <= 1 && area.Left >= chip.Right, $"{b.Content} is at {area}, the computer's chip at {chip}");
            Assert.True(area.Right <= width - 15.5 && area.Height >= 44, $"{b.Content} is at {area}");
        });

        // why: enough of the computer's name to tell which one it is
        Assert.True(chip.Width >= 90, string.Create(CultureInfo.InvariantCulture, $"the chip is {chip.Width} wide"));
        window.Close();
    });

    [Theory]
    [InlineData("7d-needs-you-refused", 1)]
    [InlineData("7d-needs-you-refused", 1.5)]
    [InlineData("7b-needs-you-choices", 1)]
    [InlineData("7b-needs-you-choices", 1.5)]
    public Task Send_answer_stays_above_the_keyboard_on_the_closed_phone(string fixture, double text) => OnUi(text, () =>
    {
        var (window, view) = Open(fixture, 381, 678);
        var box = window.GetVisualDescendants().OfType<TextBox>().First(static b => b.IsEffectivelyVisible);
        Assert.True(box.Focus());
        Keys(view, 678, open: true);

        box.Text = "Yes. Retry three times, then give up and tell me which check failed, with its last lines of output.";
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();

        var send = Assert.Single(box.GetVisualAncestors().OfType<StackPanel>().First().GetVisualDescendants().OfType<Button>(), static b => Equals(b.Content, "Send answer"));
        var list = send.FindAncestorOfType<ScrollViewer>()!;
        var area = Area(send, window);
        Assert.True(area.Bottom <= (678 * (1 - Keyboard)) + 0.5 && area.Top >= Area(list, window).Top, $"Send answer is at {area}, in a list at {Area(list, window)}");
        window.Close();
    });

    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    public Task The_open_phone_puts_the_terminal_away_with_one_tap(double text) => OnUi(text, () =>
    {
        var (window, _) = Open("9-mate", 866, 669);
        var box = Assert.Single(window.GetVisualDescendants().OfType<TextBox>(), static b => b.IsEffectivelyVisible);
        box.Text = "half a thought";
        var whole = box.Bounds.Width;
        Tap(window, "Terminal");
        Assert.True(box.Bounds.Width < whole);

        Tap(window, "Hide terminal");

        Assert.Equal((whole, "half a thought"), (box.Bounds.Width, box.Text));
        _ = Assert.Single(Buttons(window), static b => Equals(b.Content, "Terminal"));
        Assert.DoesNotContain(Buttons(window), static b => Equals(b.Content, "Hide terminal"));
        window.Close();
    });

    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    public Task The_way_out_of_the_terminal_says_what_the_layout_does(double text) => OnUi(text, () =>
    {
        var (window, _) = Open("9c-mate-terminal", 381, 678);
        foreach (var (width, height, words, other) in new[]
        {
            (381.0, 678.0, "Chat", "Hide terminal"),
            (866.0, 669.0, "Hide terminal", "Chat"),
            (381.0, 678.0, "Chat", "Hide terminal"),
        })
        {
            (window.Width, window.Height) = (width, height);
            Dispatcher.UIThread.RunJobs();

            var back = Assert.Single(Buttons(window), b => Equals(b.Content, words));
            Assert.Equal(string.Equals(words, "Chat", StringComparison.Ordinal) ? "Back to the chat" : words, ControlAutomationPeer.CreatePeerForElement(back).GetName());
            Assert.InRange(Area(back, window).Right, 0, width - 15.5);
            Assert.DoesNotContain(Buttons(window), b => Equals(b.Content, other));
        }

        window.Close();
    });

    private static void Tap(Window window, string words)
    {
        var button = Assert.Single(Buttons(window), b => Equals(b.Content, words));
        var spot = Area(button, window).Center;
        window.MouseDown(spot, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        window.MouseUp(spot, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    public Task Every_tab_label_stands_on_one_line(double text) => OnUi(text, () =>
    {
        var (window, _) = Open("7-needs-you", 381, 678);

        var labels = Tabs(window).Select(static t => t.GetVisualDescendants().OfType<TextBlock>().Last()).ToList();

        Assert.All(labels, l => Assert.True(l.TextLayout.TextLines.Count == 1, $"'{l.Text}' takes {l.TextLayout.TextLines.Count} lines"));
        window.Close();
    });

    // What iOS does: it says where its keyboard is, and PhoneView fits the page to it.
    private static void Keys(PhoneView view, double height, bool open)
    {
        view.Fit(default, open ? height * Keyboard : 0);
        Dispatcher.UIThread.RunJobs();
    }

    private static Rect Area(Control control, Window window) => new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

    private static IEnumerable<Button> Buttons(Window window) => window.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible);

    private static List<Button> Tabs(Window window) => [.. Buttons(window).Where(static b => b.Classes.Contains("tab"))];

    private static List<string> Badges(Window window) =>
        [.. window.GetVisualDescendants().OfType<Border>().Where(static b => b.IsEffectivelyVisible && b.Classes.Contains("badge")).Select(static b => ((TextBlock)b.Child!).Text!)];

    private static (Window Window, PhoneView View) Open(string fixture, double width, double height)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(fixture);
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, view);
    }

    private static Task OnUi(double text, Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(MateRoomTests).Assembly).Dispatch(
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

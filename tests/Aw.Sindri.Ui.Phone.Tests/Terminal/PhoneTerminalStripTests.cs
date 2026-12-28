using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Views.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>The words that lie over the terminal hide no line of it for long, and take no finger (issue 6870).</summary>
[Trait("Lane", "unit")]
public sealed class PhoneTerminalStripTests
{
    private const string Full = "This program fills the screen. Scroll it on the computer.";

    private static readonly Point _low = new(180, 400);

    private readonly FakeTerminals _terminals = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);

    [Fact]
    public Task Words_about_the_history_go_by_themselves_and_a_swipe_brings_them_back() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Terminal();
        var window = await Told(terminal, link);

        _clock.Advance(TimeSpan.FromSeconds(3.9));
        Dispatcher.UIThread.RunJobs();
        Assert.True(Says(window, Full));
        _clock.Advance(TimeSpan.FromSeconds(0.2));
        Dispatcher.UIThread.RunJobs();
        Assert.False(Says(window, Full));

        TerminalHistoryTests.Swipe(window, _low, right: 0, down: 100);
        Assert.True(Says(window, Full));
        window.Close();
    });

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    public Task A_tap_or_another_swipe_takes_them_away(int down) => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Terminal();
        var window = await Told(terminal, link);

        if (down == 0)
        {
            var finger = window.TouchBegin(_low);
            Dispatcher.UIThread.RunJobs();
            window.TouchEnd(finger, _low);
            Dispatcher.UIThread.RunJobs();
        }
        else
        {
            TerminalHistoryTests.Swipe(window, _low, right: 0, down: down);
        }

        Assert.False(Says(window, Full));
        window.Close();
    });

    [Fact]
    public Task A_finger_on_the_words_reaches_the_terminal() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Terminal();
        var window = await Told(terminal, link);
        var words = Words(window, Full)!;

        Fingers.Draw(window);
        var hit = (Visual?)window.InputHitTest(words.TranslatePoint(new Point(20, words.Bounds.Height / 2), window)!.Value);

        Assert.Same(Screen(window), hit?.GetSelfAndVisualAncestors().OfType<ScrollViewer>().FirstOrDefault());
        window.Close();
    });

    // a picture taller than the view, and one that fits it
    [Theory]
    [InlineData(40, 300)]
    [InlineData(10, 600)]
    public Task The_top_of_the_last_picture_can_be_scrolled_out_from_under_the_words(int rows, int height) => OnUi(async () =>
    {
        var link = _terminals.Add();
        _terminals.AddNothing();
        using var terminal = Terminal();
        _ = terminal.TakeTools();
        var window = Show(terminal, height);
        link.Say(TerminalHistoryTests.Screen(rows, back: 0, hist: 0));
        var pane = Pane(window);
        await Until(() => pane.Height > 100);
        var key = Place(window, "Esc");
        Assert.True(Top(pane, window) <= Screen(window).TranslatePoint(default, window)!.Value.Y);

        link.Break();
        await Until(() => Retry(window) is not null);
        Screen(window).Offset = default;
        Dispatcher.UIThread.RunJobs();

        var retry = Retry(window)!;
        Assert.True(Top(pane, window) >= retry.TranslatePoint(new Point(0, retry.Bounds.Height), window)!.Value.Y - 0.5, "the picture starts at " + Top(pane, window).ToString(CultureInfo.InvariantCulture) + ", under the words");
        Assert.Equal(key, Place(window, "Esc"));
        window.Close();
    });

    private static TerminalPaneControl Pane(Window window) => window.GetVisualDescendants().OfType<TerminalPaneControl>().Single();

    private static double Top(Control pane, Window window) => pane.TranslatePoint(default, window)!.Value.Y;

    private static ScrollViewer Screen(Window window) =>
        Pane(window).GetVisualAncestors().OfType<ScrollViewer>().First();

    private static Button? Retry(Window window) => window.GetVisualDescendants().OfType<Button>()
        .SingleOrDefault(static b => b.IsEffectivelyVisible && b.Bounds.Height > 0 && (string.Equals(b.Content as string, "Retry", StringComparison.Ordinal) || string.Equals(b.Content as string, "Try again", StringComparison.Ordinal)));

    private static Point Place(Window window, string name) => window.GetVisualDescendants().OfType<Button>()
        .Single(b => b.IsEffectivelyVisible && string.Equals(AutomationProperties.GetName(b), name, StringComparison.Ordinal))
        .TranslatePoint(default, window)!.Value;

    private static TextBlock? Words(Window window, string said) =>
        window.GetVisualDescendants().OfType<TextBlock>().SingleOrDefault(t => t.IsEffectivelyVisible && string.Equals(t.Text, said, StringComparison.Ordinal));

    private static bool Says(Window window, string said) => Words(window, said) is not null;

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 500 && !done(); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }

        Dispatcher.UIThread.RunJobs();
        Assert.True(done(), "the terminal never got there");
    }

    private static Window Show(PhoneTerminal terminal, int height)
    {
        var window = new Window { Width = 381, Height = height, Content = terminal.View };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    // a live full-screen program, and one swipe for older lines
    private static async Task<Window> Told(PhoneTerminal terminal, FakeTerminals.FakeLink link)
    {
        var window = Show(terminal, 678);
        link.Say(TerminalHistoryTests.Screen(20, back: 0, hist: 0, alt: true));
        await Until(() => Pane(window).Height > 100);
        TerminalHistoryTests.Swipe(window, _low, right: 0, down: 100);
        Assert.True(Says(window, Full));
        return window;
    }

    [Fact]
    public Task The_ground_round_the_picture_stays_dark_in_the_light_look() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Terminal();
        var window = await Told(terminal, link);
        window.RequestedThemeVariant = ThemeVariant.Light;
        Dispatcher.UIThread.RunJobs();

        var screen = window.GetVisualDescendants().OfType<TerminalPaneControl>().Single().FindAncestorOfType<ScrollViewer>()!.GetVisualParent<Panel>()!; // why: the pane lies in the screen's scroller
        Assert.Equal(Color.Parse("#08090a"), Assert.IsType<ISolidColorBrush>(screen.Background, exactMatch: false).Color);
        window.Close();
    });

    private PhoneTerminal Terminal() => new(_terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"), _clock);

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneTerminalStripTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);
}

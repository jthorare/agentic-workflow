using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.Views.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>A finger on the terminal looks at older lines, and "Latest" comes back. The computer is only ever asked for other lines.</summary>
[Trait("Lane", "unit")]
public sealed class TerminalHistoryTests
{
    private const string Live = """{"t":"scroll","back":0}""";
    private const string None = "No older lines here.";
    private static readonly Point _start = new(100, 200);
    private readonly FakeTerminals _terminals = new();

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(TerminalHistoryTests).Assembly)
        .Dispatch(
            async () =>
            {
                await body();
                return true;
            },
            TestContext.Current.CancellationToken);

    // why: a swipe may start the timer of a sentence, and on the real clock that timer outlives its test (#7069)
    private PhoneTerminal Open(TimeProvider? clock = null) => new(_terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"), clock ?? new FakeTimeProvider());

    // Rows are numbered from the oldest line there is, so a picture names the lines it shows.
    internal static string Screen(int rows, int back, int hist, int width = 40, bool alt = false)
    {
        var first = hist - back + 1;
        var lines = string.Join(',', Enumerable.Range(first, rows).Select(static i => string.Create(CultureInfo.InvariantCulture, $"\"line {i}\"")));
        return string.Create(
            CultureInfo.InvariantCulture,
            $$"""{"t":"frame","seq":1,"rows":[{{lines}}],"cursor":{"x":0,"y":{{rows - 1}}},"w":{{width}},"h":{{rows}},"back":{{back}},"hist":{{hist}},"inMode":0,"alt":{{(alt ? 1 : 0)}},"dead":0}""");
    }

    private static async Task Until(Func<bool> there)
    {
        for (var i = 0; !there(); i++)
        {
            Assert.True(i < 1000, "never got there");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }
    }

    private static Window Show(PhoneTerminal terminal, double width = 381, double height = 678)
    {
        var window = new Window { Width = width, Height = height, Content = terminal.View };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static TerminalPaneControl Pane(PhoneTerminal terminal) => terminal.View.GetVisualDescendants().OfType<TerminalPaneControl>().Single();

    private static ScrollViewer Scroll(PhoneTerminal terminal) => Pane(terminal).GetVisualAncestors().OfType<ScrollViewer>().First();

    private static Button? Latest(PhoneTerminal terminal) => terminal.View.GetVisualDescendants().OfType<Button>()
        .SingleOrDefault(static b => b.IsEffectivelyVisible && string.Equals(AutomationProperties.GetName(b), "Latest lines", StringComparison.Ordinal));

    // why: the button is in the tree one layout pass before it has a size, and a size read then is 0 x 0
    private static async Task<Button> LaidOutLatest(PhoneTerminal terminal)
    {
        await Until(() => Latest(terminal) is { Bounds: { Width: > 0, Height: > 0 } });
        return Latest(terminal)!;
    }

    // One finger, held still before it lifts so that nothing glides on.
    internal static void Swipe(Window window, Point from, double right, double down) => Fingers.Swipe(window, from, new Vector(right, down));

    private static int Back(string message) => int.Parse(message.AsSpan("""{"t":"scroll","back":""".Length).TrimEnd('}'), CultureInfo.InvariantCulture);

    private async Task<FakeTerminals.FakeLink> Showing(PhoneTerminal terminal, string screen, FakeTerminals.FakeLink link)
    {
        link.Say(screen);
        await Until(() => Pane(terminal).Height > 100);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(_terminals.Sent);
        return link;
    }

    [Fact]
    public Task A_swipe_down_asks_for_older_lines_and_for_nothing_else() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal);
        _ = await Showing(terminal, Screen(20, back: 0, hist: 100), link);

        Swipe(window, _start, right: 0, down: 200);
        await Until(() => _terminals.Sent.Count > 0);

        // why: a wheel or a key would reach the program on the computer; a scroll only changes which lines this phone is sent
        Assert.All(_terminals.Sent, static s => Assert.StartsWith("""{"t":"scroll","back":""", s, StringComparison.Ordinal));
        var rows = 200 / Pane(terminal).CellSize.Height;
        Assert.InRange(Back(_terminals.Sent[^1]), rows - 4, rows + 1);
        window.Close();
    });

    [Fact]
    public Task The_space_beside_a_narrow_terminal_takes_the_swipe_too() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal, 866, 669);
        _ = await Showing(terminal, Screen(12, back: 0, hist: 100), link);

        Swipe(window, new Point(800, 350), right: 0, down: 150);

        await Until(() => _terminals.Sent.Count > 0 && Back(_terminals.Sent[^1]) > 3);
        window.Close();
    });

    [Fact]
    public Task A_tall_screen_is_panned_to_its_top_before_older_lines_come() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal, 381, 500);
        _ = await Showing(terminal, Screen(60, back: 0, hist: 100), link);
        await Until(() => Scroll(terminal).Offset.Y > 150);

        Swipe(window, _start, right: 0, down: 100);
        Assert.Empty(_terminals.Sent);

        Scroll(terminal).Offset = default;
        Dispatcher.UIThread.RunJobs();
        Swipe(window, _start, right: 0, down: 100);
        await Until(() => _terminals.Sent.Count > 0);
        window.Close();
    });

    [Fact]
    public Task A_swipe_goes_no_further_than_the_oldest_line_and_swiping_up_comes_back() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal);
        _ = await Showing(terminal, Screen(20, back: 0, hist: 3), link);

        Swipe(window, _start, right: 0, down: 200);
        await Until(() => _terminals.Sent.Count > 0);
        Assert.Equal(3, Back(_terminals.Sent[^1]));

        link.Say(Screen(20, back: 3, hist: 3));
        await Until(() => Latest(terminal) is not null);
        Swipe(window, new Point(100, 400), right: 0, down: -200);
        await Until(() => string.Equals(_terminals.Sent[^1], Live, StringComparison.Ordinal));
        window.Close();
    });

    // why: on a slow link the picture for the first rows of a swipe can arrive after its last ask
    [Fact]
    public Task A_second_swipe_goes_on_from_the_last_ask_not_from_a_late_picture() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal);
        _ = await Showing(terminal, Screen(20, back: 0, hist: 100), link);
        Swipe(window, _start, right: 0, down: 200);
        var asked = Back(_terminals.Sent[^1]);
        Assert.True(asked > 5, "the first swipe asked for too little");

        link.Say(Screen(20, back: 1, hist: 100));
        await Until(() => Latest(terminal) is not null);
        _terminals.Sent.Clear();
        Swipe(window, _start, right: 0, down: 80);

        Assert.NotEmpty(_terminals.Sent);
        Assert.All(_terminals.Sent, s => Assert.True(Back(s) > asked, string.Create(CultureInfo.InvariantCulture, $"asked for {s} after {asked}")));
        window.Close();
    });

    [Fact]
    public Task A_glide_that_a_key_ended_asks_for_no_older_lines() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal, 381, 500);
        _ = await Showing(terminal, Screen(60, back: 0, hist: 100), link);
        await Until(() => Scroll(terminal).Offset.Y > 150);
        void Glide(double down) => Pane(terminal).RaiseEvent(new ScrollGestureEventArgs(id: 4242, new Vector(0, -down)));
        Glide(10);   // it still pans the live picture
        Tap(terminal, window, "Tab");

        Scroll(terminal).Offset = default;
        Dispatcher.UIThread.RunJobs();
        Glide(100);

        Assert.Equal(["""{"t":"key","key":"Tab"}"""], _terminals.Sent, StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task A_view_only_terminal_still_says_so_after_a_swipe() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal);
        link.Say("""{"t":"ready","readOnly":true}""");
        _ = await Showing(terminal, Screen(20, back: 0, hist: 0), link);

        Swipe(window, _start, right: 0, down: 200);

        Assert.Contains("View only. No older lines here.", Words(terminal), StringComparer.Ordinal);
        window.Close();
    });

    private static void Tap(PhoneTerminal terminal, Window window, string name)
    {
        var button = terminal.View.GetVisualDescendants().OfType<Button>().Single(b => string.Equals(AutomationProperties.GetName(b), name, StringComparison.Ordinal));
        var middle = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        window.TouchEnd(window.TouchBegin(middle), middle);
    }

    [Fact]
    public Task Latest_shows_only_over_older_lines_and_goes_back_to_live() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal);
        _ = await Showing(terminal, Screen(60, back: 0, hist: 100), link);
        Assert.Null(Latest(terminal));

        link.Say(Screen(60, back: 12, hist: 100));
        var button = await LaidOutLatest(terminal);
        Assert.Equal("Latest", button.Content);
        Assert.True(button.Bounds is { Width: >= 44, Height: >= 44 }, "Latest is smaller than a finger");

        // why: the button has a size before a frame with it is drawn, and a press lands on the last frame drawn
        Fingers.Draw(window);
        var middle = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        window.TouchEnd(window.TouchBegin(middle), middle);
        await Until(() => _terminals.Sent.Count == 1);
        Assert.Equal([Live], _terminals.Sent, StringComparer.Ordinal);

        link.Say(Screen(60, back: 0, hist: 100));
        await Until(() => Latest(terminal) is null && AtBottom(Scroll(terminal)));
        window.Close();
    });

    private static bool AtBottom(ScrollViewer scroll) => Math.Abs(scroll.Offset.Y + scroll.Viewport.Height - scroll.Extent.Height) < 1;

    [Fact]
    public Task New_output_and_a_folding_phone_do_not_pull_the_older_lines_away() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal, 381, 500);
        _ = await Showing(terminal, Screen(60, back: 0, hist: 100), link);
        Scroll(terminal).Offset = default;
        Dispatcher.UIThread.RunJobs();
        link.Say(Screen(60, back: 12, hist: 100));
        await Until(() => Latest(terminal) is not null);

        link.Say(Screen(60, back: 15, hist: 103));   // three new lines: the computer keeps this view on the same ones
        (window.Width, window.Height) = (866, 400);
        for (var i = 0; i < 20; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }

        Assert.Equal(0, Scroll(terminal).Offset.Y);
        Assert.NotNull(Latest(terminal));
        Assert.Empty(_terminals.Sent);
        window.Close();
    });

    [Fact]
    public Task Typing_shows_the_live_cursor_again() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal, 381, 500);
        _ = await Showing(terminal, Screen(60, back: 0, hist: 100), link);
        Scroll(terminal).Offset = default;
        Dispatcher.UIThread.RunJobs();
        link.Say(Screen(60, back: 12, hist: 100));
        await Until(() => Latest(terminal) is not null);

        Tap(terminal, window, "Tab");
        link.Say(Screen(60, back: 0, hist: 100));

        await Until(() => Latest(terminal) is null && AtBottom(Scroll(terminal)));
        Assert.Equal(["""{"t":"key","key":"Tab"}"""], _terminals.Sent, StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task A_question_about_lines_keeps_the_place_and_pasting_them_goes_live() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal, 381, 500);
        _ = await Showing(terminal, Screen(60, back: 0, hist: 100), link);
        Scroll(terminal).Offset = default;
        Dispatcher.UIThread.RunJobs();
        link.Say(Screen(60, back: 12, hist: 100));
        await Until(() => Latest(terminal) is not null);

        _ = terminal.View.GetVisualDescendants().OfType<TextBox>().Single().Focus();
        window.KeyTextInput("one\ntwo\n");
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(Latest(terminal));
        Assert.Empty(_terminals.Sent);

        Tap(terminal, window, "Paste the lines");
        link.Say(Screen(60, back: 0, hist: 100));

        await Until(() => Latest(terminal) is null && AtBottom(Scroll(terminal)));
        Assert.Equal(["""{"t":"paste","text":"one\ntwo\n"}"""], _terminals.Sent, StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task A_new_link_starts_live() => OnUi(async () =>
    {
        var link = _terminals.Add();
        var next = _terminals.Add();
        using var terminal = Open(TimeProvider.System);
        var window = Show(terminal, 381, 500);
        _ = await Showing(terminal, Screen(60, back: 0, hist: 100), link);
        Scroll(terminal).Offset = default;
        Dispatcher.UIThread.RunJobs();
        link.Say(Screen(60, back: 12, hist: 100));
        await Until(() => Latest(terminal) is not null);

        link.Break();
        await Until(() => Latest(terminal) is null);
        next.Say(Screen(60, back: 0, hist: 100));

        await Until(() => AtBottom(Scroll(terminal)));
        Assert.Empty(_terminals.Sent);
        window.Close();
    });

    // why: a ground that ends inside a line leaves the lower half of its letters under the words
    [Fact]
    public Task The_ground_under_the_words_over_a_live_picture_ends_where_a_line_ends() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal);
        _ = await Showing(terminal, Screen(20, back: 0, hist: 0, alt: true), link);

        Swipe(window, _start, right: 0, down: 200);
        Dispatcher.UIThread.RunJobs();

        var words = terminal.View.GetVisualDescendants().OfType<TextBlock>().Single(static t => t.IsEffectivelyVisible && t.Text?.StartsWith("This program", StringComparison.Ordinal) == true);
        var ground = words.GetVisualAncestors().OfType<Panel>().SelectMany(static p => p.Children.OfType<Border>()).First();
        var pane = Pane(terminal);
        var end = ground.TranslatePoint(new Point(0, ground.Bounds.Height), window)!.Value.Y;
        var lines = (end - pane.TranslatePoint(default, window)!.Value.Y) / pane.CellSize.Height;
        Assert.InRange(Math.Abs(lines - Math.Round(lines, MidpointRounding.ToEven)) * pane.CellSize.Height, 0, 1);
        Assert.True(end >= words.TranslatePoint(new Point(0, words.Bounds.Height), window)!.Value.Y, "the ground ends over the words");
        window.Close();
    });

    // why: a wheel would type arrow keys into a program that takes no mouse, and a picture doesn't say whether it does. A Rex block never has older lines
    [Theory]
    [InlineData(true, "This program fills the screen. Scroll it on the computer.")]
    [InlineData(false, None)]
    public Task Where_there_are_no_older_lines_a_swipe_says_so_and_sends_nothing(bool alt, string words) => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal);
        _ = await Showing(terminal, Screen(20, back: 0, hist: 0, alt: alt), link);
        Assert.DoesNotContain(words, Words(terminal), StringComparer.Ordinal);

        Swipe(window, _start, right: 0, down: 200);

        Assert.Contains(words, Words(terminal), StringComparer.Ordinal);
        Assert.Null(Latest(terminal));
        Assert.Empty(_terminals.Sent);

        link.Say(Screen(20, back: 0, hist: 5));
        await Until(() => !Words(terminal).Contains(words, StringComparer.Ordinal));
        window.Close();
    });

    [Fact]
    public Task The_sentence_goes_away_by_itself_after_4_seconds() => OnUi(async () =>
    {
        var clock = new FakeTimeProvider();
        var link = _terminals.Add();
        using var terminal = Open(clock);
        var window = Show(terminal);
        _ = await Showing(terminal, Screen(20, back: 0, hist: 0), link);
        Swipe(window, _start, right: 0, down: 200);

        clock.Advance(TimeSpan.FromSeconds(4) - TimeSpan.FromMilliseconds(1));
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(None, Words(terminal), StringComparer.Ordinal);

        clock.Advance(TimeSpan.FromMilliseconds(1));
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain(None, Words(terminal), StringComparer.Ordinal);
        window.Close();
    });

    // why: each test has a UI thread of its own. A timer that asks for "the" UI thread when it fires reaches the next test's, and one that is
    // still being made ends the whole test program (#7069)
    [Fact]
    public async Task A_timer_that_outlives_its_screen_leaves_the_next_UI_thread_alone()
    {
        var clock = new FakeTimeProvider();
        PhoneTerminal? left = null;
        _ = await OnUi(async () =>
        {
            var link = _terminals.Add();
            left = Open(clock);   // not disposed, as a screen that only closes its window
            var window = Show(left);
            _ = await Showing(left, Screen(20, back: 0, hist: 0), link);
            Swipe(window, _start, right: 0, down: 200);
            Assert.Contains(None, Words(left), StringComparer.Ordinal);
            window.Close();
        });

        _ = await OnUi(() =>
        {
            clock.Advance(TimeSpan.FromSeconds(4));
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(None, Words(left!), StringComparer.Ordinal);
            left!.Dispose();
            return Task.CompletedTask;
        });
    }

    private static IEnumerable<string?> Words(PhoneTerminal terminal) => terminal.View.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsVisible).Select(static t => t.Text);

    [Fact]
    public Task A_sideways_swipe_only_pans() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal);
        _ = await Showing(terminal, Screen(20, back: 0, hist: 100, width: 200), link);

        Swipe(window, new Point(300, 200), right: -200, down: 0);

        Assert.True(Scroll(terminal).Offset.X > 100, "the terminal did not pan sideways");
        Assert.Empty(_terminals.Sent);
        window.Close();
    });

    [Theory]
    [InlineData("closed", 381, 678, 1.0)]
    [InlineData("open", 866, 669, 1.0)]
    [InlineData("closed-large", 381, 678, 1.5)]
    [InlineData("open-large", 866, 669, 1.5)]
    public Task A_picture_of_older_lines_at_the_phones_sizes(string name, int width, int height, double text) => OnUi(async () =>
    {
        PhoneTextScale.Apply(Application.Current!.Resources, text);
        try
        {
            var link = _terminals.Add();
            using var terminal = Open();
            var window = Show(terminal, width, height);
            link.Say(Screen(40, back: 12, hist: 100));
            var button = await LaidOutLatest(terminal);
            var corner = button.TranslatePoint(new Point(button.Bounds.Width, button.Bounds.Height), window)!.Value;
            Assert.True(corner.X <= width && corner.Y <= height, "Latest hangs off the phone");
            FrameFile.Save(window, "phone-terminal-older-" + name);
            window.Close();
        }
        finally
        {
            PhoneTextScale.Apply(Application.Current!.Resources, 1);
        }
    });
}

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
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

[Trait("Lane", "unit")]
public sealed class PhoneTerminalTests
{
    private static readonly string _wide = """{"t":"frame","seq":1,"rows":[""" + string.Join(',', Enumerable.Repeat('"' + new string('x', 200) + '"', 60))
        + """],"cursor":{"x":0,"y":0},"w":200,"h":60,"inMode":0,"alt":0,"dead":0}""";

    private readonly FakeTerminals _terminals = new();

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneTerminalTests).Assembly)
        .Dispatch(
            async () =>
            {
                await body();
                return true;
            },
            TestContext.Current.CancellationToken);

    private const string NoAnswer = "Your computer didn't answer in time.";

    private PhoneTerminal Open(TimeProvider? clock = null) => new(_terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"), clock);

    private static IEnumerable<Button> Buttons(PhoneTerminal terminal) => terminal.View.GetVisualDescendants().OfType<Button>().Where(static b => b.IsVisible);

    private static Button Button(PhoneTerminal terminal, string says) => Assert.Single(Buttons(terminal), b => string.Equals(b.Content as string, says, StringComparison.Ordinal));

    private static async Task Until(Func<bool> there)
    {
        for (var i = 0; !there(); i++)
        {
            Assert.True(i < 1000, "never got there");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }
    }

    // why: a link's own timer is made without a time, so what is left are the pauses between two dials
    private static int Paused(PauseClock clock) => clock.Pauses.Count(static p => p > TimeSpan.Zero);

    private static IEnumerable<string?> Words(PhoneTerminal terminal) => terminal.View.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsVisible).Select(static t => t.Text);

    private static Window Show(PhoneTerminal terminal, double width, double height)
    {
        var window = new Window { Width = width, Height = height, Content = terminal.View };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static string Screen(int rows, string last) => """{"t":"frame","seq":2,"rows":[""" + string.Concat(Enumerable.Range(1, rows - 1).Select(static i => string.Create(CultureInfo.InvariantCulture, $"\"line {i}\","))) + '"' + last + '"'
        + """],"cursor":{"x":0,"y":""" + (rows - 1).ToString(CultureInfo.InvariantCulture) + """},"w":40,"h":""" + rows.ToString(CultureInfo.InvariantCulture) + ""","inMode":0,"alt":0,"dead":0}""";

    [Fact]
    public Task The_cursor_line_stays_in_view_until_the_person_scrolls_away() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal, 866, 669);
        link.Say("""{"t":"ready","resizable":false}""");   // a window that keeps its size: the text grows with the phone
        var scroll = terminal.View.GetVisualDescendants().OfType<ScrollViewer>().Single(static s => s.FindDescendantOfType<TerminalPaneControl>() is not null);
        link.Say(Screen(3, "first"));
        await Until(() => scroll.Extent.Height > 0);
        link.Say(Screen(60, "newest"));   // the cursor moves below the fold after the first picture
        await Until(() => scroll.Offset.Y > 0 && AtBottom(scroll));

        var pane = terminal.View.GetVisualDescendants().OfType<TerminalPaneControl>().Single();
        var openSize = pane.TerminalFontSize;
        (window.Width, window.Height) = (381, 400);
        await Until(() => pane.TerminalFontSize < openSize && AtBottom(scroll));   // the text is smaller on the closed phone
        scroll.Offset = new Vector(0, 10);
        Dispatcher.UIThread.RunJobs();
        // The font determines the cell height. Wait for all 80 rows at the same height as the first 60.
        var cellHeight = pane.Height / 60;
        link.Say(Screen(80, "newer"));
        await Until(() => pane.Height == 80 * cellHeight && scroll.Extent.Height > pane.Height);

        Assert.Equal(new Vector(0, 10), scroll.Offset);
        window.Close();
    });

    // why: following used to lay out from inside a layout pass, which overflowed the stack as the keyboard came up or the phone folded
    [Fact]
    public Task The_view_changes_size_while_pictures_arrive_and_access_ends() => OnUi(async () =>
    {
        var link = _terminals.Add();
        _ = _terminals.Add(closeCode: 4401);
        using var terminal = Open();
        var window = Show(terminal, 381, 678);
        for (var i = 0; i < 6; i++)
        {
            link.Say(Screen(40 + (i * 5), "newest"));
            (window.Width, window.Height) = i % 2 == 0 ? (866, 400) : (381, 678);
            Dispatcher.UIThread.RunJobs();
        }

        link.Break();
        await Until(() => terminal.Streaming.IsCompleted);
        Dispatcher.UIThread.RunJobs();

        Assert.Contains("This phone's access ended. Pair it again on the computer.", Words(terminal), StringComparer.Ordinal);
        window.Close();
    });

    // why: a Rex block is cut off at what the hello says and offers no "Fit to phone"; a tmux window ignores it, and is asked for the phone's size later
    [Fact]
    public Task The_hello_asks_for_a_wide_screen() => OnUi(async () =>
    {
        _ = _terminals.Add();
        using var terminal = Open();

        await Until(() => _terminals.Opened.Count == 1);

        Assert.Equal((200, 200), (_terminals.Opened[0].Cols, _terminals.Opened[0].Rows));
    });

    private static bool AtBottom(ScrollViewer scroll) => Math.Abs(scroll.Offset.Y + scroll.Viewport.Height - scroll.Extent.Height) < 1;

    [Theory]
    [InlineData("closed", 381, 678, 1.0)]
    [InlineData("open", 866, 669, 1.0)]
    [InlineData("closed-large", 381, 678, 1.5)]
    [InlineData("open-large", 866, 669, 1.5)]
    public Task A_picture_of_the_live_view_at_the_phones_sizes(string name, int width, int height, double text) => OnUi(async () =>
    {
        // why: the session's app is PhoneApp, set by TestAppBuilder
        PhoneTextScale.Apply(Application.Current!.Resources, text);
        try
        {
            var link = _terminals.Add();
            using var terminal = Open();
            var window = Show(terminal, width, height);
            link.Say(Screen(40, "> waiting for your reply"));
            await Until(() => terminal.View.GetVisualDescendants().OfType<TerminalPaneControl>().Single().Height > 400);
            FrameFile.Save(window, "phone-terminal-" + name);
            window.Close();
        }
        finally
        {
            PhoneTextScale.Apply(Application.Current!.Resources, 1);
        }
    });

    [Fact]
    public Task Opening_the_phone_keeps_the_place_and_asks_for_the_new_size() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal, 466, 678);
        link.Say("""{"t":"ping"}""");
        link.Say(_wide);
        var scroll = terminal.View.GetVisualDescendants().OfType<ScrollViewer>().Single(static s => s.FindDescendantOfType<TerminalPaneControl>() is not null);
        await Until(() => scroll.Extent.Width > 1000);
        scroll.Offset = new Vector(120, 40);
        Dispatcher.UIThread.RunJobs();

        (window.Width, window.Height) = (951, 669);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new Vector(120, 40), scroll.Offset);
        Assert.Equal(["""{"t":"pong"}"""], _terminals.Sent, StringComparer.Ordinal);
        Assert.Equal(2, _terminals.Sizes.Count);
        Assert.True(_terminals.Sizes[1].Cols > _terminals.Sizes[0].Cols, "the opened phone asked for no more columns");
        _ = Assert.Single(_terminals.Opened);
        window.Close();
    });

    [Fact]
    public Task A_revoked_phone_is_told_why() => OnUi(async () =>
    {
        var link = _terminals.Add();
        _ = _terminals.Add(closeCode: 4401);
        using var terminal = Open();
        var window = Show(terminal, 466, 678);
        link.Say(FakeTerminals.Frame);
        link.Break();

        await Until(() => terminal.Streaming.IsCompleted);

        Assert.Contains("This phone's access ended. Pair it again on the computer.", Words(terminal), StringComparer.Ordinal);
        window.Close();
    });

    [Theory]
    [InlineData(4016, "This session ended.")]
    [InlineData(4999, "The live view stopped.")]
    public Task A_close_code_says_what_happened_and_offers_Retry(int code, string words) => OnUi(async () =>
    {
        _ = _terminals.Add(closeCode: code);
        using var terminal = Open();
        var window = Show(terminal, 381, 678);

        await Until(() => terminal.Streaming.IsCompleted);

        Assert.Contains(words, Words(terminal), StringComparer.Ordinal);
        _ = Button(terminal, "Retry");
        _ = Assert.Single(_terminals.Opened);
        window.Close();
    });

    [Fact]
    public Task A_computer_that_did_not_answer_is_asked_again_with_a_growing_pause_until_it_draws() => OnUi(async () =>
    {
        var clock = new PauseClock();
        for (var i = 0; i < 6; i++)
        {
            _ = _terminals.Add(closeCode: 4017);
        }

        var link = _terminals.Add();
        using var terminal = Open(clock);
        var window = Show(terminal, 381, 678);
        var dials = 1;

        foreach (var pause in (int[])[1, 2, 4, 8, 15, 15])
        {
            await Until(() => _terminals.Opened.Count == dials && Paused(clock) == dials);
            Assert.Contains(NoAnswer, Words(terminal), StringComparer.Ordinal);
            _ = Button(terminal, "Try again");
            clock.Advance(TimeSpan.FromSeconds(pause) - TimeSpan.FromMilliseconds(1));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(dials, _terminals.Opened.Count);
            clock.Advance(TimeSpan.FromMilliseconds(1));
            dials++;
        }

        link.Say(FakeTerminals.Frame);
        await Until(() => !Words(terminal).Contains(NoAnswer, StringComparer.Ordinal));
        Assert.Equal(7, _terminals.Opened.Count);
        Assert.DoesNotContain(Buttons(terminal), static b => string.Equals(b.Content as string, "Try again", StringComparison.Ordinal) || string.Equals(b.Content as string, "Retry", StringComparison.Ordinal));
        window.Close();
    });

    [Fact]
    public Task The_last_picture_stays_while_the_computer_is_asked_again_and_the_pauses_start_over() => OnUi(async () =>
    {
        var clock = new PauseClock();
        var first = _terminals.Add();
        _ = _terminals.Add(closeCode: 4017);
        var again = _terminals.Add();
        _ = _terminals.Add(closeCode: 4017);
        using var terminal = Open(clock);
        var window = Show(terminal, 381, 678);
        var pane = terminal.View.GetVisualDescendants().OfType<TerminalPaneControl>().Single();
        first.Say(FakeTerminals.Frame);
        await Until(() => pane.Width > 1);
        var drawn = pane.Width;

        first.Close(4017);
        await Until(() => Words(terminal).Contains(NoAnswer, StringComparer.Ordinal));
        Assert.Equal((drawn, true), (pane.Width, pane.Dimmed));
        clock.Advance(TimeSpan.FromSeconds(1));
        await Until(() => _terminals.Opened.Count == 2 && Paused(clock) == 2);
        clock.Advance(TimeSpan.FromSeconds(2));
        await Until(() => _terminals.Opened.Count == 3);
        again.Say(FakeTerminals.Frame);
        await Until(() => !pane.Dimmed);

        again.Close(4017);
        await Until(() => Words(terminal).Contains(NoAnswer, StringComparer.Ordinal) && Paused(clock) == 3);
        clock.Advance(TimeSpan.FromSeconds(1));   // the pauses start over after a picture
        await Until(() => _terminals.Opened.Count == 4);
        window.Close();
    });

    [Fact]
    public Task Try_again_asks_at_once() => OnUi(async () =>
    {
        _ = _terminals.Add(closeCode: 4017);
        var link = _terminals.Add();
        using var terminal = Open(new FakeTimeProvider());
        var window = Show(terminal, 381, 678);
        await Until(() => Words(terminal).Contains(NoAnswer, StringComparer.Ordinal));

        Button(terminal, "Try again").RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));

        await Until(() => _terminals.Opened.Count == 2);
        link.Say(FakeTerminals.Frame);
        await Until(() => !Words(terminal).Contains("Connecting…", StringComparer.Ordinal));
        window.Close();
    });

    [Theory]
    [InlineData(4016, "This session ended.", true)]
    [InlineData(4401, "This phone's access ended. Pair it again on the computer.", false)]
    public Task An_end_or_a_refusal_stops_the_asking(int code, string words, bool retry) => OnUi(async () =>
    {
        var clock = new PauseClock();
        _ = _terminals.Add(closeCode: 4017);
        _ = _terminals.Add(closeCode: code);
        using var terminal = Open(clock);
        var window = Show(terminal, 381, 678);

        await Until(() => Paused(clock) == 1);
        clock.Advance(TimeSpan.FromSeconds(1));
        await Until(() => terminal.Streaming.IsCompleted);
        clock.Advance(TimeSpan.FromMinutes(1));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(2, _terminals.Opened.Count);
        Assert.Contains(words, Words(terminal), StringComparer.Ordinal);
        Assert.Equal(retry, Buttons(terminal).Any(static b => string.Equals(b.Content as string, "Retry", StringComparison.Ordinal)));
        window.Close();
    });

    // why: the computer is still being asked; a socket that breaks meanwhile says nothing about the session
    [Fact]
    public Task A_drop_while_the_computer_is_asked_again_does_not_stop_the_asking() => OnUi(async () =>
    {
        var clock = new PauseClock();
        _ = _terminals.Add(closeCode: 4017);
        _terminals.AddNothing();
        var broken = _terminals.Add();
        var link = _terminals.Add();
        broken.Break();
        using var terminal = Open(clock);
        var window = Show(terminal, 381, 678);
        var dials = 1;

        foreach (var pause in (int[])[1, 2, 4])
        {
            await Until(() => _terminals.Opened.Count == dials && Paused(clock) == dials);
            Assert.False(terminal.Streaming.IsCompleted);
            Assert.Contains(NoAnswer, Words(terminal), StringComparer.Ordinal);
            clock.Advance(TimeSpan.FromSeconds(pause));
            dials++;
        }

        link.Say(FakeTerminals.Frame);
        await Until(() => !Words(terminal).Contains(NoAnswer, StringComparer.Ordinal));
        Assert.Equal(4, _terminals.Opened.Count);
        window.Close();
    });

    // why: the page and the app leaving the screen both close the terminal this way
    [Fact]
    public Task A_terminal_that_leaves_the_screen_asks_no_more() => OnUi(async () =>
    {
        var clock = new PauseClock();
        _ = _terminals.Add(closeCode: 4017);
        PhoneTerminal? terminal = null;
        using var sheet = new TerminalSheet(() => terminal = Open(clock));
        sheet.Shown(on: true);
        await Until(() => _terminals.Opened.Count == 1);

        sheet.Shown(on: false);
        await Until(() => terminal!.Streaming.IsCompleted);
        clock.Advance(TimeSpan.FromMinutes(5));
        Dispatcher.UIThread.RunJobs();

        _ = Assert.Single(_terminals.Opened);
    });

    [Fact]
    public Task Disposing_closes_the_socket() => OnUi(async () =>
    {
        var link = _terminals.Add();
        var terminal = Open();
        link.Say(FakeTerminals.Frame);

        terminal.Dispose();
        await Until(() => link.Disposed);
    });
}

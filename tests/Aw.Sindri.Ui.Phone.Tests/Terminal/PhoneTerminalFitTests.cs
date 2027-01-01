using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>What the terminal leaves room for: its last row under the sideways scroll bar, and "Fit to phone" only where the size can change.</summary>
[Trait("Lane", "unit")]
public sealed class PhoneTerminalFitTests
{
    private const int Rows = 40;

    private static readonly string _screen = """{"t":"frame","seq":1,"rows":[""" + string.Join(',', Enumerable.Repeat('"' + new string('g', 80) + '"', Rows))
        + """],"cursor":{"x":0,"y":39},"w":80,"h":40,"inMode":0,"alt":0,"dead":0}""";

    // only the last of the rows has ink, all of it letters with tails
    private static string Tails
    {
        get
        {
            var rows = JsonSerializer.Serialize(Enumerable.Repeat("", Rows - 1).Append(string.Concat(Enumerable.Repeat("pgy ", 20))));
            return $$"""{"t":"frame","seq":1,"rows":{{rows}},"cursor":{"x":0,"y":39},"w":80,"h":40,"inMode":0,"alt":0,"dead":0}""";
        }
    }

    private readonly FakeTerminals _terminals = new();

    [Fact]
    public Task The_last_row_stays_clear_of_the_sideways_scroll_bar() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var (window, scroll, pane) = await Drawn(terminal, link, 500);   // short enough that 40 rows scroll up and down
        Assert.True(scroll.Extent.Width > scroll.Viewport.Width, "the screen is not wider than the phone");

        await Until(() => scroll.Offset.Y > 0 && Math.Abs(scroll.Offset.Y + scroll.Viewport.Height - scroll.Extent.Height) < 1);
        var clear = scroll.Bounds.Height - pane.TranslatePoint(new Point(0, pane.Bounds.Height), scroll)!.Value.Y;

        // why: the bar's 4, the tails' 2 and 1 between, as numbers: the pixel test below runs only with frames
        Assert.True(clear >= 6.9, string.Create(CultureInfo.InvariantCulture, $"{clear} under the last row"));
        FrameFile.Save(window, "phone-terminal-last-row");
        window.Close();
    });

    // why: a "p", a "g" and a "y" reach below their row's cell, so the pixels are read, not the cell's box
    [Theory]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(53d / 17, false)]
    [InlineData(53d / 17, true)]
    public Task The_tails_of_the_last_row_end_above_the_scroll_bar(double text, bool light) => OnUi(async () =>
    {
        Assert.SkipUnless(string.Equals(Environment.GetEnvironmentVariable("AW_UI_FRAMES"), "1", StringComparison.Ordinal), "pixels are drawn only with AW_UI_FRAMES=1");
        var app = Application.Current!;
        var previous = app.RequestedThemeVariant;
        try
        {
            app.RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark;
            PhoneTextScale.Apply(app.Resources, text);
            var link = _terminals.Add();
            using var terminal = Open();
            var (window, scroll, _) = await Drawn(terminal, link, 500, Tails);
            await Until(() => scroll.Offset.Y > 0 && Math.Abs(scroll.Offset.Y + scroll.Viewport.Height - scroll.Extent.Height) < 1);
            var thumb = scroll.GetVisualDescendants().OfType<ScrollBar>().Single(static b => b.Orientation == Avalonia.Layout.Orientation.Horizontal)
                .GetVisualDescendants().OfType<Thumb>().Single();
            var bar = new Rect(thumb.Bounds.Size).TransformToAABB(thumb.TransformToVisual(window)!.Value);
            FrameFile.Save(window, string.Create(CultureInfo.InvariantCulture, $"phone-terminal-tails-{(light ? "light-" : "")}{text:0}"));

            scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;   // the ink alone, where the bar would lie over it
            Dispatcher.UIThread.RunJobs();
            var ink = InkBottom(window, new Rect(scroll.TranslatePoint(default, window)!.Value, scroll.Bounds.Size));

            Assert.True(ink <= bar.Top, string.Create(CultureInfo.InvariantCulture, $"the ink ends at {ink}, the bar is drawn from {bar.Top}"));
            window.Close();
        }
        finally
        {
            PhoneTextScale.Apply(app.Resources, 1);
            app.RequestedThemeVariant = previous;
        }
    });

    // why: the prompt and the cursor stand in the first column
    [Theory]
    [InlineData(381)]
    [InlineData(866)]
    public Task The_first_column_is_8_points_inside_the_terminals_ground(int width) => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var (window, scroll, pane) = await Drawn(terminal, link, 678);
        window.Width = width;
        Dispatcher.UIThread.RunJobs();

        var ground = scroll.FindAncestorOfType<Panel>()!;
        Assert.Equal(8, pane.TranslatePoint(default, ground)!.Value.X);
        Assert.Equal(8, ground.Bounds.Width - scroll.TranslatePoint(new Point(scroll.Bounds.Width, 0), ground)!.Value.X);
        window.Close();
    });

    // why: five heights in a row, so that some leave less under a whole number of rows than the space kept there
    [Theory]
    [InlineData(640)]
    [InlineData(643)]
    [InlineData(646)]
    [InlineData(649)]
    [InlineData(652)]
    public Task Fit_asks_for_no_more_rows_than_show_above_the_space(int height) => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var (window, scroll, pane) = await Drawn(terminal, link, height);

        var asked = Assert.Single(_terminals.Sizes).Rows;
        Assert.True((asked * pane.CellSize.Height) + PhoneTerminal.UnderLastRow <= scroll.Viewport.Height + 0.5, string.Create(CultureInfo.InvariantCulture, $"{asked} rows of {pane.CellSize.Height} in {scroll.Viewport.Height}"));
        window.Close();
    });

    [Theory]
    [InlineData(""","resizable":false""", false)]
    [InlineData(""","resizable":true""", true)]
    [InlineData("", true)]
    public Task Fit_is_offered_unless_the_computer_says_the_size_stays(string field, bool offered) => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        link.Say("""{"t":"ready","readOnly":false""" + field + "}");
        var (window, _, _) = await Drawn(terminal, link, 678);

        var buttons = terminal.View.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible).Select(static b => b.Content as string).ToList();

        Assert.Equal(offered, buttons.Contains("Fit to phone", StringComparer.Ordinal));
        _ = Assert.Single(terminal.View.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && b.Content is Panel);   // "Type" stays
        FrameFile.Save(window, offered ? "phone-terminal-fit-offered" : "phone-terminal-fit-hidden");
        window.Close();
    });

    // why: the button must not come back while the next stream has yet to say
    [Fact]
    public Task Fit_stays_hidden_while_the_same_session_connects_again() => OnUi(async () =>
    {
        var link = _terminals.Add();
        _ = _terminals.Add();
        using var terminal = Open();
        link.Say("""{"t":"ready","resizable":false}""");
        var (window, _, _) = await Drawn(terminal, link, 678);

        link.Break();
        await Until(() => _terminals.Opened.Count == 2);

        Assert.DoesNotContain(terminal.View.GetVisualDescendants().OfType<Button>(), static b => b.IsVisible && string.Equals(b.Content as string, "Fit to phone", StringComparison.Ordinal));
        window.Close();
    });

    // why: "Retry" starts a new stream, which must not offer the button before the computer has spoken again
    [Fact]
    public Task Fit_stays_hidden_when_a_person_asks_for_the_session_again() => OnUi(async () =>
    {
        var link = _terminals.Add();
        _ = _terminals.Add();
        using var terminal = Open();
        link.Say("""{"t":"ready","resizable":false}""");
        var (window, _, _) = await Drawn(terminal, link, 678);
        link.Close(4016);
        var retry = terminal.View.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Content as string, "Retry", StringComparison.Ordinal));
        await Until(() => retry.IsVisible);

        retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(() => _terminals.Opened.Count == 2);

        Assert.DoesNotContain(terminal.View.GetVisualDescendants().OfType<Button>(), static b => b.IsVisible && string.Equals(b.Content as string, "Fit to phone", StringComparison.Ordinal));
        window.Close();
    });

    [Fact]
    public Task A_session_that_stops_being_resizable_hides_Fit_and_is_sent_no_more_sizes() => OnUi(async () =>
    {
        var link = _terminals.Add();
        var next = _terminals.Add();
        using var terminal = Open();
        link.Say("""{"t":"ready","resizable":true}""");
        var (window, _, _) = await Drawn(terminal, link, 678);
        var fit = terminal.View.GetVisualDescendants().OfType<ToggleButton>().Single(static b => string.Equals(b.Content as string, "Fit to phone", StringComparison.Ordinal));
        Assert.True(fit.IsChecked);
        _ = Assert.Single(_terminals.Sizes);

        next.Say("""{"t":"ready","resizable":false}""");
        next.Say(_screen);
        link.Break();
        await Until(() => !fit.IsVisible);
        (window.Width, window.Height) = (866, 669);
        Dispatcher.UIThread.RunJobs();

        Assert.False(fit.IsChecked);
        _ = Assert.Single(_terminals.Sizes);
        window.Close();
    });

    // The first empty pixel row under the lowest thing drawn in the area, which has nothing near 40 points above its bottom.
    private static int InkBottom(Window window, Rect area)
    {
        using var frame = window.CaptureRenderedFrame()!;
        using var pixels = frame.Lock();
        int At(int x, int y) => Marshal.ReadInt32(pixels.Address, (y * pixels.RowBytes) + (x * 4));
        var empty = At((int)area.Left + 1, (int)area.Bottom - 40);
        for (var y = (int)area.Bottom - 1; y > area.Bottom - 30; y--)
        {
            for (var x = (int)area.Left; x < (int)area.Right - 16; x++)
            {
                if (Differs(At(x, y), empty))
                {
                    return y + 1;
                }
            }
        }

        Assert.Fail("no ink at the bottom of the terminal");
        return 0;
    }

    // why: an edge's faint smoothing is not ink
    private static bool Differs(int one, int other) => Enumerable.Range(0, 3).Any(c => Math.Abs(((one >> (8 * c)) & 255) - ((other >> (8 * c)) & 255)) > 24);

    private PhoneTerminal Open() => new(_terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"));

    private static async Task<(Window Window, ScrollViewer Scroll, TerminalPaneControl Pane)> Drawn(PhoneTerminal terminal, FakeTerminals.FakeLink link, int height, string? screen = null)
    {
        var window = new Window { Width = 381, Height = height, Content = terminal.View };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        link.Say(screen ?? _screen);
        var pane = terminal.View.GetVisualDescendants().OfType<TerminalPaneControl>().Single();
        await Until(() => pane.Bounds.Height > 400);
        return (window, pane.FindAncestorOfType<ScrollViewer>()!, pane);
    }

    private static async Task Until(Func<bool> seen)
    {
        for (var i = 0; i < 500 && !seen(); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }

        Assert.True(seen(), "it never showed");
    }

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneTerminalFitTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);
}

using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>The terminal's own text for a person who chose a large text size in the phone's Settings: it grows from 11, up to 17.</summary>
[Trait("Lane", "integration")]
public sealed class PhoneTerminalLargeTextTests
{
    private const double Largest = 53d / 17;   // iOS's body at its largest setting over its default

    [Theory]
    [InlineData(1, 381, 11)]
    [InlineData(1.2, 381, 13.2)]
    [InlineData(1.5, 381, 16.5)]
    [InlineData(Largest, 381, 17)]
    [InlineData(1.5, 866, 16.5)]
    [InlineData(Largest, 866, 17)]
    public Task A_wide_session_s_text_grows_with_the_phone_s(double text, int width, double size) => WallScreen.OnUi(text, async () =>
    {
        using var wall = await WallScreen.Show(200, width);
        FrameFile.Save(wall.Window, string.Create(CultureInfo.InvariantCulture, $"phone-large-terminal-{text * 10:0}-{width}"));

        var pane = wall.Panes()[0];
        var scroll = pane.FindAncestorOfType<ScrollViewer>()!;
        Assert.Equal(size, pane.TerminalFontSize, 0.001);
        Assert.True(scroll.Extent.Width > scroll.Viewport.Width, "nothing to scroll sideways to");
        Assert.Empty(wall.Computers["a"].Sent);   // larger text alone resizes nothing on the computer
    });

    [Fact]
    public Task Fit_to_phone_wins_over_the_text_size() => WallScreen.OnUi(Largest, async () =>
    {
        using var wall = await WallScreen.Show(40, 381);
        var pane = wall.Panes()[0];
        Assert.Equal(17, pane.TerminalFontSize, 0.001);

        var fit = wall.Area(wall.Buttons("Fit to phone")[0]).Center;
        wall.Window.TouchEnd(wall.Window.TouchBegin(fit), fit);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(11, pane.TerminalFontSize);
    });

    [Fact]
    public Task A_text_size_chosen_while_the_terminal_shows_is_drawn_at_once() => WallScreen.OnUi(1, async () =>
    {
        using var wall = await WallScreen.Show(200, 381);
        var pane = wall.Panes()[0];

        PhoneTextScale.Apply(Application.Current!.Resources, 1.5);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(16.5, pane.TerminalFontSize, 0.001);
    });

    // why: a person who reads column 45 of line 10 goes on reading it
    [Fact]
    public Task A_person_who_scrolled_away_keeps_the_place() => WallScreen.OnUi(1, async () =>
    {
        var (terminal, window, scroll, pane, _) = await Scrollable();
        using var shown = terminal;
        scroll.Offset = new Vector(45 * pane.CellSize.Width, 10 * pane.CellSize.Height);
        Dispatcher.UIThread.RunJobs();

        PhoneTextScale.Apply(Application.Current!.Resources, 1.5);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(16.5, pane.TerminalFontSize, 0.001);
        Assert.Equal(45, scroll.Offset.X / pane.CellSize.Width, 0.1);
        Assert.Equal(10, scroll.Offset.Y / pane.CellSize.Height, 0.1);
        window.Close();
    });

    [Fact]
    public Task With_Fit_to_phone_on_another_text_size_moves_and_asks_nothing() => WallScreen.OnUi(1, async () =>
    {
        var (terminal, window, scroll, pane, computer) = await Scrollable();
        using var shown = terminal;
        var fit = window.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(AutomationProperties.GetName(b), "Fit to phone", StringComparison.Ordinal));
        var at = fit.TranslatePoint(new Point(fit.Bounds.Width / 2, fit.Bounds.Height / 2), window)!.Value;
        window.TouchEnd(window.TouchBegin(at), at);
        Dispatcher.UIThread.RunJobs();
        scroll.Offset = new Vector(45 * pane.CellSize.Width, 10 * pane.CellSize.Height);
        Dispatcher.UIThread.RunJobs();
        var (place, asked) = (scroll.Offset, computer.Sent.Count);

        PhoneTextScale.Apply(Application.Current!.Resources, 1.5);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(11, pane.TerminalFontSize);
        Assert.Equal(place, scroll.Offset);
        Assert.Equal(asked, computer.Sent.Count);
        window.Close();
    });

    // The iPhone Duo with its keyboard up: closed, with the status column at the right, and open.
    [Theory]
    [InlineData(466, 678, 85, 270)]
    [InlineData(866, 669, 0, 268)]
    public Task The_largest_text_leaves_five_lines_above_the_keyboard(int width, int height, int column, int keyboard) => WallScreen.OnUi(Largest, async () =>
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make("8-live-wall");
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        await Until(() => window.GetVisualDescendants().OfType<Button>().Any(static b => b.IsEffectivelyVisible && string.Equals(AutomationProperties.GetName(b), "Type", StringComparison.Ordinal)));

        view.Fit(new Thickness(0, 0, column, 0), keyboard);
        _ = window.GetVisualDescendants().OfType<TextBox>().First(static b => b.IsEffectivelyVisible).Focus();
        Dispatcher.UIThread.RunJobs();
        var pane = window.GetVisualDescendants().OfType<TerminalPaneControl>().First(static p => p.IsEffectivelyVisible);
        var seen = pane.FindAncestorOfType<ScrollViewer>()!.Viewport.Height;
        var lines = Math.Floor((seen - PhoneTerminal.UnderLastRow) / pane.CellSize.Height);
        FrameFile.Save(window, string.Create(CultureInfo.InvariantCulture, $"phone-large-terminal-keyboard-{width}"));
        // why: the headless session always gives a test its output
        TestContext.Current.TestOutputHelper!.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{seen} points, {lines} lines of {pane.CellSize.Height} at size {pane.TerminalFontSize}"));
        Assert.True(lines >= 5, string.Create(CultureInfo.InvariantCulture, $"{lines} lines of {pane.CellSize.Height} in {seen} points"));
        Assert.Equal(17, pane.TerminalFontSize, 0.001);
        window.Close();
    });

    // A terminal wider and longer than the closed phone, at its live end.
    private static async Task<(PhoneTerminal Terminal, Window Window, ScrollViewer Scroll, TerminalPaneControl Pane, FakeTerminals Computer)> Scrollable()
    {
        var rows = string.Join(',', Enumerable.Repeat('"' + new string('g', 200) + '"', 80));
        var terminals = new FakeTerminals();
        var link = terminals.Add();
        var terminal = new PhoneTerminal(terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"));
        var window = new Window { Width = 381, Height = 500, Content = terminal.View };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        link.Say("""{"t":"frame","seq":1,"rows":[""" + rows + """],"cursor":{"x":0,"y":79},"w":200,"h":80,"inMode":0,"alt":0,"dead":0}""");
        var pane = window.GetVisualDescendants().OfType<TerminalPaneControl>().Single();
        var scroll = pane.FindAncestorOfType<ScrollViewer>()!;
        await Until(() => scroll.Offset.Y > 0 && !pane.Dimmed);
        return (terminal, window, scroll, pane, terminals);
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
}

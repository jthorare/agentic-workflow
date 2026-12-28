using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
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

    // The closed phone with its status column and its keyboard up, which covers 270 of its 678.
    [Fact]
    public Task The_largest_text_leaves_five_lines_above_the_keyboard() => WallScreen.OnUi(Largest, async () =>
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make("8-live-wall");
        var window = new Window { Width = 381, Height = 678, Content = view };
        window.Show();
        for (var i = 0; i < 500 && !window.GetVisualDescendants().OfType<Button>().Any(static b => b.IsEffectivelyVisible && string.Equals(AutomationProperties.GetName(b), "Type", StringComparison.Ordinal)); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }

        view.Fit(new Thickness(0, 0, 85, 0), 270);
        _ = window.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible).Focus();
        Dispatcher.UIThread.RunJobs();
        var pane = window.GetVisualDescendants().OfType<TerminalPaneControl>().Single(static p => p.IsEffectivelyVisible);
        var seen = pane.FindAncestorOfType<ScrollViewer>()!.Viewport.Height;
        var lines = Math.Floor((seen - PhoneTerminal.UnderLastRow) / pane.CellSize.Height);
        FrameFile.Save(window, "phone-large-terminal-keyboard");
        // why: the headless session always gives a test its output
        TestContext.Current.TestOutputHelper!.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{seen} points, {lines} lines of {pane.CellSize.Height} at size {pane.TerminalFontSize}"));
        Assert.True(lines >= 5, string.Create(CultureInfo.InvariantCulture, $"{lines} lines of {pane.CellSize.Height} in {seen} points"));
        Assert.Equal(17, pane.TerminalFontSize, 0.001);
        window.Close();
    });
}

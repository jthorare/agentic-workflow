using System.Globalization;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>The text of a window that keeps its size grows until the columns fill the pane, from 11 to 17. A window that can change is asked for what fits at 11.</summary>
[Trait("Lane", "integration")]
public sealed class PhoneTerminalTextFillTests
{
    [Theory]
    [InlineData(40, 381, 11.5, 16)]
    [InlineData(80, 381, 11, 11)]
    [InlineData(200, 381, 11, 11)]
    [InlineData(40, 866, 16.5, 17)]
    public Task The_text_fills_the_pane_up_to_17(int columns, int width, double least, double most) => WallScreen.OnUi(1, async () =>
    {
        using var wall = await WallScreen.Show(columns, width, resizes: false);
        FrameFile.Save(wall.Window, string.Create(CultureInfo.InvariantCulture, $"phone-text-{columns}-{width}"));

        var pane = wall.Panes()[0];
        var scroll = pane.FindAncestorOfType<ScrollViewer>()!;
        Assert.InRange(pane.TerminalFontSize, least, most);
        if (pane.TerminalFontSize is > 11 and < 17)
        {
            Assert.InRange(pane.Width, scroll.Viewport.Width - (columns * 0.25), scroll.Viewport.Width + 0.5);
        }

        if (columns >= 80)
        {
            Assert.True(scroll.Extent.Width > scroll.Viewport.Width, "nothing to scroll sideways to");
        }
    });

    [Fact]
    public Task Growing_and_shrinking_the_text_asks_the_computer_for_nothing() => WallScreen.OnUi(1, async () =>
    {
        using var wall = await WallScreen.Show(40, 381, resizes: false);

        await wall.Resize(866);
        await wall.Resize(381);
        wall.Window.Height = 408;
        Dispatcher.UIThread.RunJobs();

        Assert.All(wall.Computers.Values, static c => Assert.Empty(c.Sent));
        Assert.All(wall.Computers.Values, static c => Assert.Empty(c.Sizes));
    });

    // why: 11 gives the most columns and rows there are
    [Fact]
    public Task A_window_that_can_change_is_asked_for_what_fits_at_11() => WallScreen.OnUi(1, async () =>
    {
        using var wall = await WallScreen.Show(40, 381);
        var pane = wall.Panes()[0];
        var viewport = pane.FindAncestorOfType<ScrollViewer>()!.Viewport;

        Assert.Equal(11, pane.TerminalFontSize);
        var (cols, rows) = Assert.Single(wall.Computers["a"].Sizes);
        Assert.Equal((int)(viewport.Width / pane.CellSize.Width), cols);
        Assert.InRange(rows * pane.CellSize.Height, viewport.Height - PhoneTerminal.UnderLastRow - pane.CellSize.Height, viewport.Height);
    });
}

using System.Globalization;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>The terminal's text grows until the columns fill the pane, from 11 to 17, and that alone never resizes the computer's window.</summary>
[Trait("Lane", "integration")]
public sealed class PhoneTerminalTextFillTests
{
    [Theory]
    [InlineData(40, 381, 11.5, 16)]
    [InlineData(80, 381, 11, 11)]
    [InlineData(200, 381, 11, 11)]
    [InlineData(40, 866, 17, 17)]
    public Task The_text_fills_the_pane_up_to_17(int columns, int width, double least, double most) => WallScreen.OnUi(1, async () =>
    {
        using var wall = await WallScreen.Show(columns, width);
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
        using var wall = await WallScreen.Show(40, 381);

        await wall.Resize(866);
        await wall.Resize(381);
        wall.Window.Height = 408;
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(wall.Computers["a"].Sent);
        Assert.Empty(wall.Computers["b"].Sent);
    });

    // why: Fit asks for the columns and rows that show at 11, the most there are, and the text stays 11 while it is on
    [Fact]
    public Task Fit_asks_for_what_fits_at_11() => WallScreen.OnUi(1, async () =>
    {
        using var wall = await WallScreen.Show(40, 381);
        var pane = wall.Panes()[0];
        Assert.True(pane.TerminalFontSize > 11);
        var viewport = pane.FindAncestorOfType<ScrollViewer>()!.Viewport;

        Fingers.Draw(wall.Window);
        var fit = wall.Area(wall.Buttons("Fit to phone")[0]).Center;
        wall.Window.TouchEnd(wall.Window.TouchBegin(fit), fit);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(11, pane.TerminalFontSize);
        using var asked = JsonDocument.Parse(Assert.Single(wall.Computers["a"].Sent));
        Assert.Equal((int)(viewport.Width / pane.CellSize.Width), asked.RootElement.GetProperty("cols").GetInt32());
        Assert.InRange(asked.RootElement.GetProperty("rows").GetInt32() * pane.CellSize.Height, 1, viewport.Height);
    });
}

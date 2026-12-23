using Avalonia;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Frames.SystemPage.Tests.Views;

/// <summary>The pixels of one drawn System page frame, with the checks the suites make on them.</summary>
internal sealed class ScreenshotPixels(Window window, byte[] bytes, int width, bool rgba)
{
    // The dark palette: Surface1, Canvas, Success and Surface3. Sample opaque interiors, away from glyph antialiasing.
    private const int Surface = 0x141517;

    public void CheckCardEdges(Border panel)
    {
        Assert.Equal(0x08090A, At(panel, -3, 32));
        Assert.Equal(Surface, At(panel, 0, 32));
        Assert.Equal(Surface, At(panel, 12, 32));
        Assert.Equal(Surface, At(panel, 48, 0));
    }

    public void CheckTitleInset(Border panel)
    {
        var firstInk = Enumerable.Range(0, 40).First(x => Enumerable.Range(24, 22).Any(y => Bright(panel, x, y)));
        Assert.InRange(firstInk, 24, 26);
    }

    public void CheckDisplayInk(TextBlock display)
    {
        var inkRows = Enumerable.Range(0, (int)display.Bounds.Height)
            .Count(y => Enumerable.Range(0, (int)display.Bounds.Width).Any(x => Bright(display, x, y)));
        Assert.True(inkRows >= 26, "The display word should draw at least 26 rows of bright pixels.");
    }

    public void CheckBacklogTicks(Control bar)
    {
        var w = Assert.IsType<double>(window.FindResource("Size.Tick.W"));
        var h = Assert.IsType<double>(window.FindResource("Size.Tick.H"));
        var gap = Assert.IsType<double>(window.FindResource("Size.Tick.Gap"));
        var max = Assert.IsType<int>(window.FindResource("Size.Tick.Max"));
        Assert.Equal(40, max);
        Assert.Equal(((w + gap) * max) - gap, bar.Bounds.Width);
        Assert.Equal(h, bar.Bounds.Height);
        for (var i = 0; i < max; i++)
        {
            var start = (int)((w + gap) * i);
            CheckTick(bar, start + (int)(w / 2), (int)(h / 2), lit: i < 20);
            Assert.Equal(Surface, At(bar, start + (int)w + 1, (int)(h / 2)));
        }
    }

    public void CheckAmberWarning(Control glyph)
    {
        var ink = Enumerable.Range(0, (int)glyph.Bounds.Width)
            .SelectMany(x => Enumerable.Range(0, (int)glyph.Bounds.Height).Select(y => At(glyph, x, y)));
        Assert.Contains(ink, rgb => (rgb >> 16) > 200 && ((rgb >> 8) & 255) is > 115 and < 175 && (rgb & 255) < 100);
    }

    public void CheckServiceRun(Border tick, bool failed) => Assert.Equal(failed ? 0xEB5757 : 0x2EB75B, At(tick, 2, 10));

    public void CheckTick(Control tick, int x, int y, bool lit) => Assert.Equal(lit ? 0x2EB75B : 0x222326, At(tick, x, y));

    private bool Bright(Control control, int x, int y) => (At(control, x, y) >> 16) > 140;

    private int At(Control control, int x, int y)
    {
        var origin = control.TranslatePoint(default, window) ?? throw new InvalidOperationException("Control outside window");
        var i = ((((int)origin.Y + y) * width) + (int)origin.X + x) * 4;
        var red = bytes[i + (rgba ? 0 : 2)];
        var blue = bytes[i + (rgba ? 2 : 0)];
        return (red << 16) | (bytes[i + 1] << 8) | blue;
    }
}

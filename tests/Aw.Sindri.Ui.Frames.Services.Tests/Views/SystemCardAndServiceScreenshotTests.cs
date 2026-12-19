using System.Globalization;
using System.Net;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Platform;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Frames.Services.Tests.Views;

/// <summary>Compare actual Skia pixels at 1000, 1280 and 1728 for typical, empty and recorded service runs.</summary>
[Lane(TestLane.Integration)]
public sealed partial class SystemCardAndServiceScreenshotTests : FrameHost
{
    internal static RouteAnswer CleanIndex(bool typical) => new(HttpStatusCode.OK, typical
        ? """{"sources":[{"source":"github","phase":"live","usable":true,"complete":true,"lastSync":null,"lastCode":null,"pull":"idle","records":60,"lastCommit":"2026-12-16T16:00:00Z"}],"concepts":{"enabled":true,"embedded":30,"pending":30}}"""
        : """{"sources":[],"concepts":{"enabled":true,"embedded":0,"pending":0}}""");

    [Theory]
    [InlineData(1000, true)]
    [InlineData(1000, false)]
    [InlineData(1280, true)]
    [InlineData(1280, false)]
    [InlineData(1728, true)]
    [InlineData(1728, false)]
    public Task Typical_and_empty_1000_1280_1728_screenshots_show_borderless_cards_display_backlog_and_service_run_ticks(int width, bool typical) => OnUi(async () =>
    {
        Server.IndexStatusAnswer = CleanIndex(typical);
        Server.ServiceView = RouteAnswer.Api("services", "ran-ok");
        var (window, shell) = await Connected(width: width);
        shell.GoTo(PageId.System);
        var name = string.Create(CultureInfo.InvariantCulture, $"system-pixels-{width}-{(typical ? "typical" : "empty")}");
        Frame(window, name, prefix: "");
        CheckScreenshot(window, pixels =>
        {
            pixels.CheckCardEdges(Named<Border>(window, "Headline"));
            pixels.CheckDisplayInk(Named<TextBlock>(window, "HeadlineWord"));
        });

        var panel = Named<Border>(window, "ContextIndexPanel");
        panel.BringIntoView();
        Frame(window, name + "-backlog", prefix: "");
        CheckScreenshot(window, pixels =>
        {
            pixels.CheckCardEdges(panel);
            pixels.CheckTitleInset(panel);
            if (typical)
            {
                var bar = Named<Control>(window, "ContextIndexTicks");
                pixels.CheckBacklogTicks(bar);
            }
            else
            {
                var empty = Named<Border>(window, "EmptyBacklogTrack");
                Assert.Equal(Assert.IsType<double>(window.FindResource("Size.Tick.W")), empty.Bounds.Height);
                pixels.CheckTick(empty, 12, 2, lit: false);
            }
        });
        CheckServiceTicks(window, name + "-service-ticks");
    });

    // The default headless build has no pixels. The Skia proof run must produce a bitmap for every saved frame.
    internal static void CheckScreenshot(Window window, Action<ScreenshotPixels> check)
    {
        if (!string.Equals(Environment.GetEnvironmentVariable("AW_UI_FRAMES"), "1", StringComparison.Ordinal))
        {
            return;
        }

        using var bitmap = window.CaptureRenderedFrame();
        Assert.NotNull(bitmap);
        var size = bitmap.PixelSize;
        var bytes = GC.AllocateArray<byte>(size.Width * size.Height * 4, pinned: true);
        bitmap.CopyPixels(new PixelRect(size), Marshal.UnsafeAddrOfPinnedArrayElement(bytes, 0), bytes.Length, size.Width * 4);
        check(new ScreenshotPixels(window, bytes, size.Width, bitmap.Format == PixelFormat.Rgba8888));
    }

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
}

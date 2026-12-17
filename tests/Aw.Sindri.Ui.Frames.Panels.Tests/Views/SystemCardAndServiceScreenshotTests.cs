using System.Globalization;
using System.Net;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Platform;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Frames.Panels.Tests.Views;

/// <summary>Compare actual Skia pixels at both 1000 and 1280 for typical, empty and recorded service runs.</summary>
[Lane(TestLane.Integration)]
public sealed class SystemCardAndServiceScreenshotTests : FrameHost
{
    internal static RouteAnswer CleanIndex(bool typical) => new(HttpStatusCode.OK, typical
        ? """{"sources":[{"source":"github","phase":"live","usable":true,"complete":true,"lastSync":null,"lastCode":null,"pull":"idle","records":60,"lastCommit":"2026-12-16T16:00:00Z"}],"concepts":{"enabled":true,"embedded":30,"pending":30}}"""
        : """{"sources":[],"concepts":{"enabled":true,"embedded":0,"pending":0}}""");

    [Theory]
    [InlineData(1000, true)]
    [InlineData(1000, false)]
    [InlineData(1280, true)]
    [InlineData(1280, false)]
    public Task Typical_and_empty_1000_and_1280_screenshots_show_borderless_cards_24px_insets_display_ink_and_backlog_ticks(int width, bool typical) => OnUi(async () =>
    {
        Server.IndexStatusAnswer = CleanIndex(typical);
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
                for (var i = 0; i < 40; i++)
                {
                    pixels.CheckTick(bar, (9 * i) + 2, 10, lit: i < 20);
                }
            }
            else
            {
                pixels.CheckTick(Named<Border>(window, "EmptyBacklogTrack"), 12, 2, lit: false);
            }
        });
    });

    [Theory]
    [InlineData(1000)]
    [InlineData(1280)]
    public Task Service_run_tick_pixels_at_1000_and_1280_appear_only_on_the_service_with_a_run(int width) => OnUi(async () =>
    {
        Server.IndexStatusAnswer = CleanIndex(typical: true);
        Server.ServiceView = RouteAnswer.Api("services", "ran-ok");
        var (window, shell) = await Connected(width: width);
        shell.GoTo(PageId.System);
        Settle(window);
        var list = Named<ItemsControl>(window, "ServicesList");
        var tick = Assert.Single(list.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("run-tick") && b.IsEffectivelyVisible);
        Assert.Contains("heartbeat", SystemPublicationFramesTests.Words(Assert.IsType<Grid>(tick.Parent)), StringComparison.Ordinal);
        Assert.IsType<Grid>(tick.Parent).BringIntoView();
        Frame(window, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"system-service-run-{width}"), prefix: "");
        CheckScreenshot(window, pixels => pixels.CheckTick(tick, 2, 10, lit: true));
    });

    // The default headless build has no pixels. The Skia proof run must produce a bitmap for every saved frame.
    private static void CheckScreenshot(Window window, Action<ScreenshotPixels> check)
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

    private sealed class ScreenshotPixels(Window window, byte[] bytes, int width, bool rgba)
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

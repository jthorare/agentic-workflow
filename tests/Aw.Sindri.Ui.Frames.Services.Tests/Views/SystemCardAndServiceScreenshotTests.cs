using System.Globalization;
using Avalonia.Controls;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using static Aw.Sindri.Ui.Frames.SystemPage.Tests.Views.SystemPageFrames;

namespace Aw.Sindri.Ui.Frames.Services.Tests.Views;

/// <summary>Compare actual Skia pixels at 1000, 1280 and 1728 for typical, empty and recorded service runs.</summary>
[Lane(TestLane.Integration)]
public sealed partial class SystemCardAndServiceScreenshotTests : FrameHost
{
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
}

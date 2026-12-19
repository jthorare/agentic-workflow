using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Frames.Services.Tests.Views;

public sealed partial class SystemCardAndServiceScreenshotTests
{
    [Fact]
    public Task Pausing_a_service_keeps_its_failed_run_visible_and_accessible() => OnUi(async () =>
    {
        Server.ServiceView = new RouteAnswer(System.Net.HttpStatusCode.OK,
            """{"services":[{"name":"heartbeat","every":"5s","paused":true,"lastRun":{"slot":"2026-01-01T00:00:00.0000000Z","outcome":"failed","code":"SND-SCHED-001","ranAt":"2026-01-01T00:00:00.0000000Z"},"nextSlot":null,"job":null,"actions":["run","resume"],"description":"Records that Sindri is alive.","pausedBy":"human:cli","pausedAt":"2026-01-01T00:00:00.0000000Z"}],"empty":null,"asOf":{"cursor":2,"ledgerHead":2,"projectedAt":"2026-01-01T00:00:00.0000000Z","rebuilding":false,"stalled":false}}""");
        var (window, shell) = await Connected(s => s.Health.ServiceCard is [{ IsPaused: true, HasFailed: true }], width: 1000);
        shell.GoTo(PageId.System);
        Settle(window);
        var list = Named<ItemsControl>(window, "ServicesList");
        var why = Assert.Single(list.GetVisualDescendants().OfType<TextBlock>(),
            text => text.IsEffectivelyVisible && text.Text?.StartsWith("Paused by you", StringComparison.Ordinal) == true);
        Assert.Contains("Last run failed", why.Text, StringComparison.Ordinal);
        Assert.Equal(why.Text, Avalonia.Automation.AutomationProperties.GetName(why));
    });

    [Theory]
    [InlineData(1000)]
    [InlineData(1280)]
    [InlineData(1728)]
    public Task Service_tick_tracks_the_latest_failed_run_without_inventing_a_history(int width) => OnUi(async () =>
    {
        Server.IndexStatusAnswer = CleanIndex(typical: true);
        Server.ServiceView = RouteAnswer.Api("services", "ran-failed");
        var (window, shell) = await Connected(width: width);
        shell.GoTo(PageId.System);
        Settle(window);
        CheckServiceTicks(window, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"system-service-run-{width}"), failed: true);
    });

    private static void CheckServiceTicks(Window window, string name, bool failed = false)
    {
        var list = Named<ItemsControl>(window, "ServicesList");
        var tick = Assert.Single(list.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("run-tick") && b.IsEffectivelyVisible);
        Assert.Contains("heartbeat", SystemPublicationFramesTests.Words(Assert.IsType<Grid>(tick.Parent)), StringComparison.Ordinal);
        var rows = list.GetVisualDescendants().OfType<Grid>().Where(g => g.Classes.Contains("data-row")).ToList();
        Assert.All(rows, row => Assert.Equal(36, row.Bounds.Height));
        var noRun = Assert.Single(rows, row => SystemPublicationFramesTests.Words(row).Contains("context-upkeep", StringComparison.Ordinal));
        Assert.Contains("not run yet", SystemPublicationFramesTests.Words(noRun), StringComparison.Ordinal);
        var blank = Assert.Single(Assert.IsType<Grid>(noRun.Parent).Children.OfType<Border>());
        Assert.False(blank.IsEffectivelyVisible);
        Assert.IsType<Grid>(tick.Parent).BringIntoView();
        Frame(window, name, prefix: "");
        Assert.Equal(Assert.IsType<double>(window.FindResource("Size.Tick.W")), tick.Bounds.Width);
        Assert.Equal(Assert.IsType<double>(window.FindResource("Size.Tick.H")), tick.Bounds.Height);
        CheckScreenshot(window, pixels => pixels.CheckServiceRun(tick, failed));
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(1280)]
    [InlineData(1728)]
    public Task Agent_counts_are_visible_numbers_in_stronger_ink_on_36px_rows(int width) => OnUi(async () =>
    {
        Server.Current = A.Status() with { Sessions = new SessionCountsView(Live: 16, Asking: 3, Problems: 0, Running: 12) };
        Server.IndexStatusAnswer = CleanIndex(typical: true);
        var (window, shell) = await Connected(width: width);
        shell.GoTo(PageId.System);
        Settle(window);
        var card = Named<Border>(window, "AgentsCard");
        card.BringIntoView();
        Frame(window, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"system-agent-counts-{width}"), prefix: "");
        var rows = Named<ItemsControl>(window, "AgentsRows").GetVisualDescendants().OfType<Grid>().Where(g => g.Classes.Contains("data-row"));
        Assert.Collection(rows, row => CheckCount(row, "Working", "12"), row => CheckCount(row, "Asking you", "3"), row => CheckCount(row, "Problems", "0"));
        Assert.Contains("30 of 60 records embedded", SystemPublicationFramesTests.Words(Named<Border>(window, "ContextIndexPanel")), StringComparison.Ordinal);
    });

    private static void CheckCount(Grid row, string name, string count)
    {
        Assert.Equal(36, row.Bounds.Height);
        var label = Assert.IsType<TextBlock>(row.Children[0]);
        var number = Assert.IsType<TextBlock>(row.Children[1]);
        Assert.True(label.IsEffectivelyVisible && number.IsEffectivelyVisible);
        Assert.Equal(name, label.Text);
        Assert.Equal(count, number.Text);
        Assert.True(number.FontSize > label.FontSize);
        Assert.Equal(FontWeight.Medium, number.FontWeight);
        Assert.Equal(FontWeight.Normal, label.FontWeight);
        Assert.NotEqual(label.Foreground, number.Foreground);
    }
}

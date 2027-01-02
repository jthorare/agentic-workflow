using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>Connections (#5223) in dark mode, including a second account on a wrapped tile.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ConnectionsLayoutFramesTests : FrameHost
{
    [Theory]
    [InlineData(1728, false)]
    [InlineData(1000, false)]
    [InlineData(1728, true)]
    [InlineData(1000, true)]
    public Task Mixed_service_actions_align_on_each_line_and_the_menu_opens(double width, bool multiple) => OnUi(async () =>
    {
        var account = multiple ? "github:international-platform-developer-experience-and-engineering" : "github:work";
        _ = Server.SeedConnection(FakeSindriApi.ConnectionRow(account, kind: "rest"));
        _ = Server.SeedConnection(FakeSindriApi.ConnectionRow(multiple ? "slack:work" : "linear:work", kind: "rest"));
        if (multiple)
        {
            _ = Server.SeedConnection(FakeSindriApi.ConnectionRow("slack:personal", kind: "rest"));
        }

        var (window, shell) = await Connected(width: width, height: 900);
        window.RequestedThemeVariant = ThemeVariant.Dark;
        shell.GoTo(PageId.Connections);
        await Until(window, () => shell.Connections.Drawn > 0 && shell.Connections.Rows.Count == (multiple ? 3 : 2));
        var variant = multiple ? "multiple" : "mixed";
        Frame(window, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{variant}-{width}"), "connections-layout-");

        var tiles = Named<ItemsControl>(window, "ConnectionTiles").GetVisualDescendants().OfType<Border>().Where(b => b.Name == "ServiceTileFrame").ToArray();
        Assert.Equal(5, tiles.Length);
        var lines = tiles.GroupBy(tile => InWindow(tile, window).Top).ToArray();
        Assert.Equal(width == 1000, lines.Length > 1);
        foreach (var line in lines)
        {
            var centers = line.Select(tile => ActionCenter(tile, window)).ToArray();
            Assert.InRange(centers.Max() - centers.Min(), 0d, 1d);
        }

        var count = InWindow(Named<TextBlock>(window, "ConnectionsHead"), window);
        var add = InWindow(Named<Button>(window, "ConnectionsAdd"), window);
        Assert.InRange(add.Left - count.Right, 0d, 32d);

        var menus = tiles.Select(tile => Named<Button>(tile, "ServiceTileMenu")).Where(menu => menu.IsEffectivelyVisible).ToArray();
        Assert.Equal(2, menus.Length);
        var last = menus[^1];
        var point = InWindow(last, window).Center;
        window.MouseMove(point);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Settle(window);
        Assert.True(last.Flyout?.IsOpen);
    });

    private static Rect InWindow(Control control, Window window) =>
        new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

    private static double ActionCenter(Border tile, Window window)
    {
        var frame = InWindow(tile, window);
        Assert.True(new Rect(window.ClientSize).Contains(frame));
        var buttons = tile.GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible).ToArray();
        foreach (var button in buttons)
        {
            var bounds = InWindow(button, window);
            Assert.True(bounds.Width > 0 && bounds.Height > 0 && frame.Contains(bounds), button.Name);
        }

        var action = Assert.Single(buttons, button => string.Equals(button.Name, "ServiceTileReplaceToken", StringComparison.Ordinal) || string.Equals(button.Name, "ServiceTilePrimary", StringComparison.Ordinal));
        var area = InWindow(action, window);
        Assert.False(area.Intersects(InWindow(Named<TextBlock>(tile, "ServiceTileSubtitle"), window)));
        return area.Center.Y;
    }
}

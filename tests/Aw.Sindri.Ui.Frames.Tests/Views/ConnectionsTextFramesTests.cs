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

namespace Aw.Sindri.Ui.Frames.Tests.Views;

[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ConnectionsTextFramesTests : FrameHost
{
    [Theory]
    [InlineData(1728, false)]
    [InlineData(1000, false)]
    [InlineData(1728, true)]
    [InlineData(1000, true)]
    public Task Page_labels_fit_without_overlapping(double width, bool multiple) => OnUi(async () =>
    {
        _ = Server.SeedConnection(FakeSindriApi.ConnectionRow(multiple ? "github:international-platform-developer-experience-and-engineering" : "github:work", kind: "rest"));
        _ = Server.SeedConnection(FakeSindriApi.ConnectionRow(multiple ? "slack:work" : "linear:work", kind: "rest"));
        if (multiple)
        {
            _ = Server.SeedConnection(FakeSindriApi.ConnectionRow("slack:personal", kind: "rest"));
        }

        var window = await ShowPage(width, multiple ? 3 : 2);
        CheckLabels(window);
    });

    [Fact]
    public Task Spotify_menu_opens_on_the_second_line() => OnUi(async () =>
    {
        _ = Server.SeedConnection(FakeSindriApi.ConnectionRow("spotify:work"));
        var window = await ShowPage(1000, 1);
        CheckLabels(window);
        var tiles = Named<ItemsControl>(window, "ConnectionTiles");
        var menu = Assert.Single(tiles.GetVisualDescendants().OfType<Button>(), button => button.IsEffectivelyVisible && string.Equals(button.Name, "ServiceTileMenu", StringComparison.Ordinal));
        var point = BoundsInWindow(menu, window).Center;
        Assert.True(point.Y > BoundsInWindow(Named<Border>(tiles, "ServiceTileFrame"), window).Bottom);
        window.MouseMove(point);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Settle(window);
        Assert.True(menu.Flyout?.IsOpen);
    });

    private async Task<Window> ShowPage(double width, int rows)
    {
        var (window, shell) = await Connected(width: width, height: 900);
        window.RequestedThemeVariant = ThemeVariant.Dark;
        shell.GoTo(PageId.Connections);
        await Until(window, () => shell.Connections.Drawn > 0 && shell.Connections.Rows.Count == rows);
        return window;
    }

    private static void CheckLabels(Window window)
    {
        var root = Named<StackPanel>(window, "ConnectionsRoot");
        var labels = root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrWhiteSpace(t.Text)).ToArray();
        Assert.Contains(labels, label => string.Equals(label.Text, "Spotify", StringComparison.Ordinal));
        var seen = new List<(Rect Bounds, string? Text)>();
        foreach (var label in labels)
        {
            var bounds = BoundsInWindow(label, window);
            var owner = label.GetVisualAncestors().OfType<Control>().First(c => c is Button || string.Equals(c.Name, "ServiceTileFrame", StringComparison.Ordinal) || c == root);
            Assert.True(bounds.Width > 0 && bounds.Height > 0 && new Rect(window.ClientSize).Contains(bounds) && BoundsInWindow(owner, window).Contains(bounds), label.Text);
            foreach (var (otherBounds, otherText) in seen)
            {
                Assert.False(otherBounds.Intersects(bounds), $"{otherText} overlaps {label.Text}");
            }

            seen.Add((bounds, label.Text));
        }
    }

    private static Rect BoundsInWindow(Control control, Window window) =>
        new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);
}

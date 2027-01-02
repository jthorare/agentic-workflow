using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Connections;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ConnectionsTextFramesTests : FrameHost
{
    private const string LongAccount = "international-platform-developer-experience-and-engineering";

    [Theory]
    [InlineData(1728, false)]
    [InlineData(1000, false)]
    [InlineData(1728, true)]
    [InlineData(1000, true)]
    public Task Page_labels_fit_without_overlapping(double width, bool multiple) => OnUi(async () =>
    {
        _ = Server.SeedConnection(FakeSindriApi.ConnectionRow(multiple ? "github:" + LongAccount : "github:work", kind: "rest"));
        _ = Server.SeedConnection(FakeSindriApi.ConnectionRow(multiple ? "slack:work" : "linear:work", kind: "rest"));
        if (multiple)
        {
            _ = Server.SeedConnection(FakeSindriApi.ConnectionRow("slack:personal", kind: "rest"));
        }

        var window = await ShowPage(width, multiple ? 3 : 2);
        CheckLabels(window);
        var list = Named<ItemsControl>(window, "ConnectionTiles");
        var cards = list.GetVisualDescendants().OfType<Border>()
            .Where(card => string.Equals(card.Name, "ServiceTileFrame", StringComparison.Ordinal)).ToArray();
        CheckHeader(window, list, cards);
        Assert.Collection(cards,
            card => CheckService(card, "GitHub", "Replace token"),
            card => CheckService(card, "Linear", multiple ? "Add token" : "Replace token"),
            card => CheckService(card, "Slack", multiple ? "Replace token" : "Add token"),
            card => CheckService(card, "Google", "Connect"),
            card => CheckService(card, "Spotify", "Connect"));
        if (multiple)
        {
            CheckLongAccount(cards[0]);
            CheckAccountRow(cards[2], "slack:work");
            CheckAccountRow(cards[2], "slack:personal");
        }
    });

    private static void CheckLongAccount(Border github)
    {
        var subtitle = Named<TextBlock>(github, "ServiceTileSubtitle");
        Assert.True(subtitle.IsEffectivelyVisible);
        Assert.Equal(LongAccount, subtitle.Text);
        Assert.Equal(TextWrapping.Wrap, subtitle.TextWrapping);
        Assert.Equal(TextTrimming.None, subtitle.TextTrimming);
        var text = subtitle.TextLayout;
        Assert.True(text.TextLines.Count > 1, "The full GitHub account should wrap");
        var rendered = string.Concat(text.TextLines.SelectMany(line => line.TextRuns).Select(run => run.Text.ToString()));
        Assert.Equal(LongAccount, rendered);
        Assert.DoesNotContain(text.TextLines, line => line.HasCollapsed || line.HasOverflowed);
        Assert.True(text.WidthIncludingTrailingWhitespace <= subtitle.Bounds.Width + 0.5);
        Assert.True(text.Height <= subtitle.Bounds.Height + 0.5);
        Assert.True(new Rect(github.Bounds.Size).Contains(BoundsIn(subtitle, github)));
    }

    private static void CheckAccountRow(Border slack, string account)
    {
        var label = Assert.Single(slack.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && string.Equals(t.Text, account, StringComparison.Ordinal));
        Assert.DoesNotContain(label.TextLayout.TextLines, line => line.HasCollapsed || line.HasOverflowed);
        var row = label.GetVisualAncestors().OfType<Grid>().First();
        var rename = Assert.Single(row.GetVisualDescendants().OfType<Button>());
        Assert.Equal("Rename", rename.Content);
        Assert.True(rename.IsEffectivelyVisible && rename.IsEffectivelyEnabled);
        Assert.True(BoundsIn(label, slack).Right <= BoundsIn(rename, slack).Left);
        Assert.True(new Rect(slack.Bounds.Size).Contains(BoundsIn(rename, slack)));
    }

    private static void CheckHeader(Window window, ItemsControl list, Border[] cards)
    {
        var header = Named<Grid>(window, "ConnectionsHeadRegion");
        var title = BoundsIn(Assert.Single(header.GetVisualDescendants().OfType<TextBlock>(), t => string.Equals(t.Text, "Connections", StringComparison.Ordinal)), window);
        var count = BoundsIn(Named<TextBlock>(header, "ConnectionsHead"), window);
        var add = BoundsIn(Named<Button>(header, "ConnectionsAdd"), window);
        var purpose = BoundsIn(Named<Border>(window, "ConnectionsPurposeName"), window);
        var services = BoundsIn(list, window);
        var first = BoundsIn(cards[0], window);
        var second = BoundsIn(cards[1], window);
        var gap = Assert.IsType<double>(header.FindResource("Size.PanelGap"));

        // The heading starts at the first card. The entire group fits above the first two cards even after wrapping.
        Assert.Equal(services.TopLeft, first.TopLeft);
        Assert.Equal(first.Left, title.Left);
        Assert.InRange(count.Left - title.Right, 0d, gap);
        Assert.InRange(add.Left - count.Right, 0d, gap);
        Assert.InRange(Math.Abs(title.Center.Y - count.Center.Y), 0d, 1d);
        Assert.InRange(Math.Abs(title.Center.Y - add.Center.Y), 0d, 1d);
        Assert.InRange(add.Right, services.Left, second.Right);
        Assert.InRange(purpose.Top - BoundsIn(header, window).Bottom, 0d, gap);
        Assert.InRange(services.Top - purpose.Bottom, 0d, gap);
    }

    private static void CheckService(Border card, string title, string action)
    {
        var service = Assert.IsType<ServiceTileViewModel>(card.DataContext);
        Assert.Contains(card.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && string.Equals(t.Text, title, StringComparison.Ordinal));
        var connected = string.Equals(action, "Replace token", StringComparison.Ordinal);
        Assert.Equal(connected, service.IsConnected);
        Assert.Equal(string.Equals(action, "Connect", StringComparison.Ordinal), service.UsesOAuth);
        var replace = Named<Button>(card, "ServiceTileReplaceToken");
        var primary = Named<Button>(card, "ServiceTilePrimary");
        Assert.Equal(connected, replace.IsEffectivelyVisible);
        Assert.Equal(!connected, primary.IsEffectivelyVisible);
        Assert.Equal(action, (connected ? replace : primary).Content);

        CheckMetadata(Named<TextBlock>(card, "ServiceTileSubtitle"));
        var lastUse = Named<TextBlock>(card, "ServiceTileLastUsed");
        Assert.Equal(connected, lastUse.IsEffectivelyVisible);
        if (connected)
        {
            Assert.Equal("Not used yet", lastUse.Text);
            Assert.True(BoundsIn(lastUse, card).Bottom <= BoundsIn(replace, card).Top);
            CheckMetadata(lastUse);
        }
    }

    private static void CheckMetadata(TextBlock label)
    {
        Assert.True(label.IsEffectivelyVisible);
        var subtle = Assert.IsType<ISolidColorBrush>(label.FindResource("Brush.InkSubtle"), exactMatch: false);
        Assert.Equal(subtle.Color, Assert.IsType<ISolidColorBrush>(label.Foreground, exactMatch: false).Color);
        Assert.Equal(Assert.IsType<double>(label.FindResource("Type.Caption.Size")), label.FontSize);
    }

    [Fact]
    public Task Spotify_menu_opens_on_the_second_line() => OnUi(async () =>
    {
        _ = Server.SeedConnection(FakeSindriApi.ConnectionRow("spotify:work"));
        var window = await ShowPage(1000, 1);
        CheckLabels(window);
        var tiles = Named<ItemsControl>(window, "ConnectionTiles");
        var menu = Assert.Single(tiles.GetVisualDescendants().OfType<Button>(), button => button.IsEffectivelyVisible && string.Equals(button.Name, "ServiceTileMenu", StringComparison.Ordinal));
        var point = BoundsIn(menu, window).Center;
        Assert.True(point.Y > BoundsIn(Named<Border>(tiles, "ServiceTileFrame"), window).Bottom);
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
            var bounds = BoundsIn(label, window);
            var owner = label.GetVisualAncestors().OfType<Control>().First(c => c is Button || string.Equals(c.Name, "ServiceTileFrame", StringComparison.Ordinal) || c == root);
            Assert.True(bounds.Width > 0 && bounds.Height > 0 && new Rect(window.ClientSize).Contains(bounds) && BoundsIn(owner, window).Contains(bounds), label.Text);
            foreach (var (otherBounds, otherText) in seen)
            {
                Assert.False(otherBounds.Intersects(bounds), $"{otherText} overlaps {label.Text}");
            }

            seen.Add((bounds, label.Text));
        }
    }

    private static Rect BoundsIn(Control control, Control ancestor) =>
        new(control.TranslatePoint(default, ancestor)!.Value, control.Bounds.Size);
}

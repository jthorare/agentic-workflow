using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Connections;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Frames.Tests.Views;

/// <summary>
/// #5223: the Connections tiles in mixed states (a connected token tile, a connected sign-in tile, one that needs a reconnect, two with no connection) at 1728 and 1000 px wide. On every tile of a
/// line the chip, the account line and the action band sit at the same y, the tiles are equally tall, and "Custom connection" ends where the tiles end. A long account name ends in an ellipsis with
/// the whole name in its tooltip, a second account is listed inside the tile, and the menu button stays inside its tile after the tiles wrap. Frames are saved under frames/ as connections-layout-*.png.
/// </summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ConnectionsLayoutFramesTests : FrameHost
{
    private const string LongLabel = "platform-engineering-production-read-only-service-account";
    private const double Slack = 0.5;

    private async Task<(Window Window, ShellViewModel Shell)> Mixed(double width, params ConnectionSeed[] seeds)
    {
        foreach (var seed in seeds)
        {
            _ = Server.SeedConnection(FakeSindriApi.ConnectionRow(seed.Name, seed.Status, seed.Kind, seed.Reason) with { LastRefreshedAt = seed.Used ? A.Noon - TimeSpan.FromMinutes(30) : null });
        }

        var (window, shell) = await Connected(width: width, height: 900);
        shell.GoTo(PageId.Connections);
        await Until(window, () => shell.Connections.Drawn > 0 && shell.Connections.Rows.Count == seeds.Length, "the Connections page never read the list");
        Settle(window);
        return (window, shell);
    }

    private static ConnectionSeed[] IssueState(string github = "github:work") =>
    [
        new(github, Kind: "rest", Used: true),
        new("linear:work"),
        new("google:work", "needs-sign-in", "oauth", "the token expired"),
    ];

    // The named control inside this tile's view only (every tile has the same element names).
    private static T In<T>(Window window, object tile, string name)
        where T : Control => window.GetVisualDescendants().OfType<T>().Single(c => string.Equals(c.Name, name, StringComparison.Ordinal) && c.GetVisualAncestors().OfType<Control>().Any(a => a.DataContext == tile));

    private static Rect Box(Visual control, Window window) => new(control.TranslatePoint(new Point(0, 0), window)!.Value, control.Bounds.Size);

    // The tiles by line: tiles whose frames start at the same y.
    private static List<List<ServiceTileViewModel>> Lines(Window window, ShellViewModel shell) =>
        [.. shell.Connections.Tiles.GroupBy(t => Math.Round(Box(In<Border>(window, t, "ServiceTileFrame"), window).Y, MidpointRounding.AwayFromZero)).OrderBy(g => g.Key).Select(g => g.ToList())];

    private static void AssertSameY(Window window, IEnumerable<ServiceTileViewModel> line, string name, Func<Rect, double> edge, string what)
    {
        var ys = line.Select(t => (t.Id, Y: edge(Box(In<Control>(window, t, name), window)))).ToList();
        Assert.True(ys.Max(y => y.Y) - ys.Min(y => y.Y) <= Slack, what + ": " + string.Join(", ", ys.Select(y => string.Create(CultureInfo.InvariantCulture, $"{y.Id} {y.Y:0.#}"))));
    }

    [Theory]
    [InlineData(1728)]
    [InlineData(1000)]
    public Task Service_status_account_and_actions_sit_at_the_same_place_on_every_tile_of_a_line(double width) => OnUi(async () =>
    {
        var (window, shell) = await Mixed(width, IssueState());
        var lines = Lines(window, shell);

        Assert.Equal(5, lines.Sum(l => l.Count));
        foreach (var line in lines)
        {
            AssertSameY(window, line, "ServiceTileChip", b => b.Y, "the chips are not on one line");
            AssertSameY(window, line, "ServiceTileSubtitle", b => b.Y, "the account lines are not on one line");
            AssertSameY(window, line, "ServiceTileFrame", b => b.Bottom, "the tiles of a line are not equally tall");
            AssertSameY(window, line, "ServiceTileActions", b => b.Y, "the action bands are not on one line");
        }

        // every action that shows is inside its tile's action band: the primary button, and "Replace token" on the connected token tile
        foreach (var tile in shell.Connections.Tiles)
        {
            var band = Box(In<StackPanel>(window, tile, "ServiceTileActions"), window);
            foreach (var name in (string[])["ServiceTilePrimary", "ServiceTileReplaceToken"])
            {
                var action = In<Button>(window, tile, name);
                if (action.IsEffectivelyVisible)
                {
                    var box = Box(action, window);
                    Assert.True(box.Y >= band.Y - Slack && box.Bottom <= band.Bottom + Slack, $"{tile.Id}: {name} is outside the action band");
                }
            }
        }

        Assert.True(In<Button>(window, Tile(shell, "github"), "ServiceTileReplaceToken").IsEffectivelyVisible, "the connected token tile has no Replace token");
        Assert.True(In<Button>(window, Tile(shell, "google"), "ServiceTilePrimary").IsEffectivelyVisible, "the tile that needs a reconnect has no Reconnect");
        Assert.True(In<TextBlock>(window, Tile(shell, "github"), "ServiceTileLastUsed").IsEffectivelyVisible, "the connected tile has no last use");
        Assert.Equal("work", In<TextBlock>(window, Tile(shell, "google"), "ServiceTileSubtitle").Text);   // the account, although it needs a reconnect
        Frame(window, string.Create(CultureInfo.InvariantCulture, $"mixed-{width}"), "connections-layout-");
    });

    [Theory]
    [InlineData(1728)]
    [InlineData(1000)]
    public Task The_heading_the_count_and_Custom_connection_sit_with_the_tiles(double width) => OnUi(async () =>
    {
        var (window, shell) = await Mixed(width, IssueState());
        var first = Lines(window, shell)[0];
        var left = first.Min(t => Box(In<Border>(window, t, "ServiceTileFrame"), window).X);
        var right = first.Max(t => Box(In<Border>(window, t, "ServiceTileFrame"), window).Right);
        var head = Box(Named<Grid>(window, "ConnectionsHeadRegion"), window);
        var add = Named<Button>(window, "ConnectionsAdd");
        var count = Named<TextBlock>(window, "ConnectionsHead");

        Assert.True(add.IsEffectivelyVisible && count.IsEffectivelyVisible);
        Assert.Equal("2 of 5 connected", count.Text);
        Assert.True(Math.Abs(head.X - left) <= Slack, string.Create(CultureInfo.InvariantCulture, $"the heading starts at {head.X:0.#}, the tiles at {left:0.#}"));
        Assert.True(Math.Abs(Box(add, window).Right - right) <= Slack, string.Create(CultureInfo.InvariantCulture, $"Custom connection ends at {Box(add, window).Right:0.#}, the tiles' first line at {right:0.#}"));
        Assert.True(Box(count, window).Right < Box(add, window).X, "the count runs into Custom connection");
    });

    [Fact]
    public Task The_menu_button_stays_inside_its_tile_and_the_window_after_the_tiles_wrap() => OnUi(async () =>
    {
        var (window, shell) = await Mixed(1000, new("github:work", Kind: "rest"), new("linear:work"), new("slack:work", Kind: "rest"), new("google:work"), new("spotify:" + LongLabel));
        var lines = Lines(window, shell);

        Assert.True(lines.Count > 1, "the tiles did not wrap at 1000 px");
        foreach (var tile in shell.Connections.Tiles)
        {
            var menu = In<Button>(window, tile, "ServiceTileMenu");
            var frame = Box(In<Border>(window, tile, "ServiceTileFrame"), window);
            var box = Box(menu, window);
            Assert.True(menu.IsEffectivelyVisible && menu.IsEnabled && menu.Focusable, $"{tile.Id}: the menu button can't be reached");
            Assert.True(box.Width > 0 && box.X >= frame.X && box.Right <= frame.Right + Slack && box.Y >= frame.Y && box.Bottom <= frame.Bottom + Slack, $"{tile.Id}: the menu button is outside its tile");
            Assert.True(frame.Right <= window.Bounds.Width + Slack, $"{tile.Id}: the tile runs past the window's right edge");
        }

        AssertSameY(window, lines[^1], "ServiceTileMenu", b => b.Y, "the menu buttons of the last line are not on one line");
        Frame(window, "wrapped-1000", "connections-layout-");
    });

    [Theory]
    [InlineData(1728)]
    [InlineData(1000)]
    public Task A_long_account_name_ends_in_an_ellipsis_inside_the_tile_and_its_tooltip_holds_the_whole_name(double width) => OnUi(async () =>
    {
        var (window, shell) = await Mixed(width, IssueState("github:" + LongLabel));
        var tile = Tile(shell, "github");
        var frame = Box(In<Border>(window, tile, "ServiceTileFrame"), window);
        var line = In<TextBlock>(window, tile, "ServiceTileSubtitle");

        Assert.Equal(LongLabel, line.Text);
        Assert.Contains(line.TextLayout.TextLines, static l => l.HasCollapsed);   // cut with an ellipsis, on one line
        _ = Assert.Single(line.TextLayout.TextLines);
        Assert.Equal("github:" + LongLabel, ToolTip.GetTip(line));
        Assert.True(Box(line, window).Right <= frame.Right + Slack, "the account line runs past the tile");
        Assert.Equal(260, frame.Width, 0.5);
        foreach (var name in (string[])["ServiceTileMenu", "ServiceTileReplaceToken"])
        {
            var box = Box(In<Button>(window, tile, name), window);
            Assert.True(box.Width > 0 && box.Right <= frame.Right + Slack, $"{name} is pushed out of the tile");
        }

        // the long name moves nothing: the tile's lines are where its neighbours' are
        var mine = Lines(window, shell).Single(l => l.Contains(tile));
        AssertSameY(window, mine, "ServiceTileSubtitle", b => b.Y, "the account lines are not on one line");
        AssertSameY(window, mine, "ServiceTileActions", b => b.Y, "the action bands are not on one line");
        Frame(window, string.Create(CultureInfo.InvariantCulture, $"long-account-{width}"), "connections-layout-");
    });

    [Theory]
    [InlineData(1728)]
    [InlineData(1000)]
    public Task A_second_account_is_listed_inside_the_tile_with_its_own_Rename(double width) => OnUi(async () =>
    {
        var (window, shell) = await Mixed(width, new("github:work", Kind: "rest", Used: true), new("linear:work"), new("linear:" + LongLabel));
        var tile = Tile(shell, "linear");
        var frame = Box(In<Border>(window, tile, "ServiceTileFrame"), window);
        var inTile = window.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.GetVisualAncestors().OfType<Control>().Any(a => a.DataContext == tile)).ToList();

        Assert.True(tile.HasMany);
        Assert.False(In<TextBlock>(window, tile, "ServiceTileSubtitle").IsEffectivelyVisible, "the first account shows twice");
        foreach (var account in (string[])["linear:work", "linear:" + LongLabel])
        {
            var name = Assert.Single(inTile.OfType<TextBlock>(), t => string.Equals(t.Text, account, StringComparison.Ordinal));
            Assert.Equal(account, ToolTip.GetTip(name));
            Assert.True(Box(name, window).Right <= frame.Right + Slack, $"{account} runs past the tile");
        }

        var renames = inTile.OfType<Button>().Where(b => b.DataContext is ConnectionRowViewModel).ToList();
        Assert.Equal(2, renames.Count);
        Assert.All(renames, b =>
        {
            var box = Box(b, window);
            Assert.True(box.Width > 0 && box.Right <= frame.Right + Slack && box.X >= frame.X, "a Rename is outside the tile");
        });
        Assert.True(Math.Abs(Box(renames[0], window).X - Box(renames[1], window).X) <= Slack, "the two Rename buttons are not in one column");

        var mine = Lines(window, shell).Single(l => l.Contains(tile));
        AssertSameY(window, mine, "ServiceTileChip", b => b.Y, "the chips are not on one line");
        AssertSameY(window, mine, "ServiceTileActions", b => b.Y, "the action bands are not on one line");
        Frame(window, string.Create(CultureInfo.InvariantCulture, $"second-account-{width}"), "connections-layout-");
    });

    private static ServiceTileViewModel Tile(ShellViewModel shell, string id) => shell.Connections.Tiles.Single(t => string.Equals(t.Id, id, StringComparison.Ordinal));

    private sealed record ConnectionSeed(string Name, string Status = "connected", string Kind = "oauth", string? Reason = null, bool Used = false);
}

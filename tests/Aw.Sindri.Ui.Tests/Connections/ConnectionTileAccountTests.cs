using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Connections;

namespace Aw.Sindri.Ui.Tests.Connections;

/// <summary>
/// #5223: the line under a tile's chip says the same thing in the same place in every state. With no connection it says what the service is for. With one it names the account, connected or not,
/// and its tooltip holds the whole connection name. With a second account the list names each one, so the line gives way to it.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ConnectionTileAccountTests
{
    private const string LongLabel = "platform-engineering-production-read-only-service-account";

    private readonly ConnectionsFixture _f = new();

    private async Task<ServiceTileViewModel> Tile(string id) => (await _f.Shown()).Tiles.Single(t => string.Equals(t.Id, id, StringComparison.Ordinal));

    [Fact]
    public async Task A_tile_with_no_connection_says_what_the_service_is_for_and_has_no_tooltip()
    {
        var tile = await Tile("github");

        Assert.Equal(("Reviews and pull requests", null, true), (tile.Subtitle, tile.SubtitleTip, tile.ShowSubtitle));
    }

    [Fact]
    public async Task A_tile_that_needs_a_reconnect_still_names_its_account()
    {
        _ = _f.Server.SeedConnection(FakeSindriApi.ConnectionRow("github:work", "needs-sign-in", "oauth", "the token expired"));

        var tile = await Tile("github");

        Assert.True(tile.NeedsAttention);
        Assert.Equal(("work", "github:work", true), (tile.Subtitle, tile.SubtitleTip, tile.ShowSubtitle));
    }

    [Fact]
    public async Task A_long_account_name_is_the_line_and_the_tooltip_holds_the_whole_connection_name()
    {
        _ = _f.Server.SeedConnection(FakeSindriApi.ConnectionRow("github:" + LongLabel, kind: "rest"));

        var tile = await Tile("github");

        Assert.Equal((LongLabel, "github:" + LongLabel), (tile.Subtitle, tile.SubtitleTip));
    }

    [Fact]
    public async Task A_second_account_lists_both_and_hides_the_single_account_line()
    {
        _ = _f.Server.SeedConnection(FakeSindriApi.ConnectionRow("linear:work"));
        _ = _f.Server.SeedConnection(FakeSindriApi.ConnectionRow("linear:" + LongLabel));

        var tile = await Tile("linear");

        Assert.True(tile.HasMany);
        Assert.False(tile.ShowSubtitle);
        Assert.Equal(["linear:work", "linear:" + LongLabel], tile.Connections.Select(c => c.Name), StringComparer.Ordinal);
        Assert.Equal("Connected", tile.StatusChip);
    }

    [Fact]
    public async Task The_account_line_comes_back_when_the_second_account_is_gone()
    {
        _ = _f.Server.SeedConnection(FakeSindriApi.ConnectionRow("linear:work"));
        _ = _f.Server.SeedConnection(FakeSindriApi.ConnectionRow("linear:home"));
        var page = await _f.Shown();
        var tile = page.Tiles.Single(t => string.Equals(t.Id, "linear", StringComparison.Ordinal));
        var raised = new List<string?>();
        tile.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        tile.Bind(tile.Connections[0]);

        Assert.True(tile.ShowSubtitle);
        Assert.Contains(nameof(ServiceTileViewModel.ShowSubtitle), raised);
        Assert.Contains(nameof(ServiceTileViewModel.SubtitleTip), raised);
    }
}

using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>The Restore button next to Make Rex Wall (issue 5537): it asks for the picked board's restore and says what came back and what stayed.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardRestoreRexWallTests
{
    private static readonly Uri _api = new("http://127.0.0.1:7410/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<(FakeSindriApi Server, BoardHubViewModel Hub)> Hub(RestoreRexWallResult? answer = null)
    {
        var server = new FakeSindriApi { RestoreWallResult = answer };
        server.SeedBoards(new ComposedBoardView(new BoardRowView("brd_1", "Checkout", ["To Do", "Done"], "acme/app"), [], [], LeftBehind: 0, Github: null));
        var hub = new BoardHubViewModel(server, new Preferences(new InMemoryPreferencesStore()));
        await hub.Refresh(_api, Token);
        return (server, hub);
    }

    [Fact]
    public async Task Restore_asks_for_the_picked_board_and_says_how_many_windows_came_back()
    {
        var (server, hub) = await Hub(new RestoreRexWallResult("brd_1", ["block:a", "block:b"], []));

        Assert.True(hub.CanRestoreRexWall);
        var allBack = await hub.RestoreRexWallAsync(Token);

        Assert.True(allBack);
        Assert.Contains("wall brd_1 --restore", server.BoardCallLog, StringComparer.Ordinal);
        Assert.Equal("Restored 2 Rex windows to the sessions they came from.", hub.SyncStatusText);
        Assert.Equal("Restore Rex windows", hub.RestoreRexWallText);
    }

    [Fact]
    public async Task A_block_that_stayed_in_the_wall_is_named_and_the_restore_is_not_clean()
    {
        var (_, hub) = await Hub(new RestoreRexWallResult("brd_1", ["block:a"], ["block:b: the block is gone (closed since the wall moved it)"]));

        var allBack = await hub.RestoreRexWallAsync(Token);

        Assert.False(allBack);
        Assert.Equal("Restored 1; 1 stayed in the wall: block:b: the block is gone (closed since the wall moved it)", hub.SyncStatusText);
    }

    [Fact]
    public async Task A_wall_that_moved_nothing_says_there_is_nothing_to_restore()
    {
        var (_, hub) = await Hub(new RestoreRexWallResult("brd_1", [], []));

        _ = await hub.RestoreRexWallAsync(Token);

        Assert.Equal("Nothing to restore: the wall moved no Rex windows.", hub.SyncStatusText);
    }
}

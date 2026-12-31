using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Wall;

/// <summary>The Work -&gt; Wall shows one board's sessions (issue 5537): the app asks Sindri for the picked board's sessions and decides nothing itself.</summary>
[Lane(TestLane.Unit)]
public sealed class WallBoardScopeTests
{
    private readonly InMemoryEndpointRecords _records = new();
    private readonly InMemoryPreferencesStore _store = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task The_wall_asks_for_the_picked_boards_sessions_and_asks_again_when_another_board_is_picked() => UiThread.Run(async () =>
    {
        _server.SeedBoards(Board("brd_1", "Checkout"), Board("brd_2", "Search"));
        var shell = await Shell();

        _ = shell.PressKey("G");
        _ = shell.PressKey("L");
        await WaitFor(() => _server.LastSessionsQuery?.Board is not null);
        var first = _server.LastSessionsQuery?.Board;

        await shell.Board.Pick("brd_2", Token);
        await WaitFor(() => string.Equals(_server.LastSessionsQuery?.Board, "brd_2", StringComparison.Ordinal));

        Assert.Equal(("brd_1", "brd_2"), (first, _server.LastSessionsQuery?.Board));
    }, Token);

    [Fact]
    public Task With_no_board_the_wall_still_asks_for_every_live_session() => UiThread.Run(async () =>
    {
        var shell = await Shell();

        _ = shell.PressKey("G");
        _ = shell.PressKey("L");
        await WaitFor(() => _server.LastSessionsQuery is not null);

        Assert.Null(_server.LastSessionsQuery?.Board);
    }, Token);

    private static ComposedBoardView Board(string id, string name) =>
        new(new BoardRowView(id, name, ["Backlog", "In Progress", "Done"], "acme/app"), [], [], 0, Github: null);

    private async Task<ShellViewModel> Shell()
    {
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, new FakeTimeProvider(A.Noon), new Preferences(_store), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await WaitFor(() => shell.State == ShellState.Normal);
        return shell;
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            await Task.Delay(5, Token);
        }
    }
}

using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Issue #6105: how long the menu bar's "Add card" waits for its board, which column it takes, and when the item is not there.</summary>
public sealed class MenuBarAddCardWaitTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7400/");

    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private BoardHubViewModel Hub() => new(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());

    private static bool Adding(BoardHubViewModel hub) => hub.Columns.Any(static c => c.IsAddingCard);

    [Fact, Lane(TestLane.Unit)]
    public Task A_request_made_before_the_first_read_opens_the_box_once_it_is_drawn() => UiThread.Run(async () =>
    {
        _server.SeedBoards(BoardSamples.Typical);
        using var hub = Hub();

        hub.BeginAddCardFromMenu();
        await hub.Refresh(_url, Token);

        Assert.True(Adding(hub));
    }, Token);

    [Fact, Lane(TestLane.Unit)]
    public Task To_Do_is_taken_before_the_first_column() => UiThread.Run(async () =>
    {
        _server.SeedBoards(new ComposedBoardView(BoardSamples.Row with { Columns = ["Backlog", "To Do"] }, [], [], 0, BoardSamples.Github));
        using var hub = Hub();
        await hub.Refresh(_url, Token);

        hub.BeginAddCardFromMenu();

        Assert.Equal("To Do", Assert.Single(hub.Columns, static c => c.IsAddingCard).Key);
    }, Token);

    [Fact, Lane(TestLane.Unit)]
    public Task A_failed_read_ends_the_wait() => UiThread.Run(async () =>
    {
        _server.SeedBoards(BoardSamples.Typical);
        _server.BoardsError = new Error("SND-UI-002", ErrorKind.Unavailable, "no answer");
        using var hub = Hub();
        await hub.Refresh(_url, Token);

        hub.BeginAddCardFromMenu();
        _server.BoardsError = null;
        await hub.Refresh(_url, Token);

        Assert.Equal((true, false), (hub.HasBoard, Adding(hub)));
    }, Token);

    [Fact, Lane(TestLane.Unit)]
    public Task A_read_with_no_boards_ends_the_wait() => UiThread.Run(async () =>
    {
        using var hub = Hub();
        await hub.Refresh(_url, Token);

        hub.BeginAddCardFromMenu();
        _server.SeedBoards(BoardSamples.Typical);
        await hub.Refresh(_url, Token);

        Assert.Equal((true, false), (hub.HasBoard, Adding(hub)));
    }, Token);

    [Fact, Lane(TestLane.Unit)]
    public Task A_linked_card_ends_the_wait() => UiThread.Run(async () =>
    {
        _server.SeedBoards(BoardSamples.Typical);
        using var hub = Hub();

        hub.BeginAddCardFromMenu();
        hub.OpenLinked("brd_1", "crd_1");
        await hub.Refresh(_url, Token);

        Assert.Equal((true, false), (hub.HasBoard, Adding(hub)));
    }, Token);

    [Fact, Lane(TestLane.Unit)]
    public Task Escape_drops_the_keys_the_box_still_waits_for() => UiThread.Run(async () =>
    {
        _server.SeedBoards(BoardSamples.Typical);
        using var hub = Hub();
        await hub.Refresh(_url, Token);
        hub.BeginAddCardFromMenu();
        Assert.NotNull(hub.AddKeysFor);

        _ = hub.HandleEscape();

        Assert.Null(hub.AddKeysFor);
    }, Token);

    [Fact, Lane(TestLane.Unit)]
    public Task The_menu_has_no_Add_card_with_the_board_turned_off() => UiThread.Run(async () =>
    {
        var store = new InMemoryPreferencesStore();
        await new Preferences(store).Update(static p => p with { BoardHubEnabled = false });
        var records = new InMemoryEndpointRecords();
        records.Write(A.Record());
        var shell = new ShellViewModel(records, _server, new FakeTimeProvider(A.Noon), new Preferences(store), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        for (var i = 0; i < 400 && (shell.State != ShellState.Normal || shell.Attention.Tray.RunningLabel.Length == 0); i++)
        {
            await Task.Delay(5, Token);
        }

        Assert.Equal((false, string.Empty), (shell.Attention.Tray.RunningLabel.Length == 0, shell.Attention.Tray.AddCardLabel));
    }, Token);
}

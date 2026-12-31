using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>
/// Board Settings archive / delete proof: two-step confirmation toggles cleanly, cancel leaves the board untouched,
/// confirming archives the active board and switches to the next remaining board (or empty state when it was the last),
/// and API errors surface inline inside Board Settings.
/// </summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardSettingsPanelArchiveTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task OnBoards(Func<Window, BoardHubViewModel, Task> body, params ComposedBoardView[] boards) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardSettingsPanelArchiveTests).Assembly).Dispatch(async () =>
        {
            _server.SeedBoards(boards);
            var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
            await hub.Refresh(_url, Token);
            var window = new Window { Content = new BoardView { DataContext = hub }, Width = 1440, Height = 860 };
            try
            {
                window.Show();
                Settle(window);
                await body(window, hub);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task Confirming_archive_removes_board_closes_settings_and_switches_to_next_board() => OnBoards(async (window, hub) =>
    {
        await hub.OpenSettingsAsync(Token);
        Settle(window);
        Assert.Equal("brd_1", hub.CurrentBoardId());
        Assert.False(hub.IsArchiveConfirming);

        hub.RequestArchiveBoard();
        Settle(window);
        Assert.True(hub.IsArchiveConfirming);
        var confirmBtn = window.GetVisualDescendants().OfType<Button>().Single(b => string.Equals(b.Name, "SettingsArchiveConfirmButton", StringComparison.Ordinal));
        Assert.True(confirmBtn.IsEffectivelyVisible);

        hub.CancelArchiveBoard();
        Settle(window);
        Assert.False(hub.IsArchiveConfirming);

        hub.RequestArchiveBoard();
        await hub.ConfirmArchiveBoardAsync(Token);
        Settle(window);

        Assert.False(hub.IsSettingsOpen);
        Assert.False(hub.IsArchiveConfirming);
        Assert.Equal("brd_2", hub.CurrentBoardId());
        _ = Assert.Single(hub.Boards);
        Assert.Contains("board-archive brd_1|archive", _server.BoardCallLog, StringComparer.Ordinal);
    }, Board("brd_1", "First Board"), Board("brd_2", "Second Board"));

    [Fact]
    public Task Archiving_the_last_board_shows_empty_state_and_refusal_surfaces_error() => OnBoards(async (window, hub) =>
    {
        await hub.OpenSettingsAsync(Token);
        Settle(window);

        _server.BoardWriteError = new Error("SND-BOARD-500", ErrorKind.Conflict, "archive refused");
        hub.RequestArchiveBoard();
        await hub.ConfirmArchiveBoardAsync(Token);
        Settle(window);

        Assert.True(hub.IsSettingsOpen);
        Assert.True(hub.HasSettingsError);
        Assert.Equal("brd_only", hub.CurrentBoardId());

        _server.BoardWriteError = null;
        hub.RequestArchiveBoard();
        await hub.ConfirmArchiveBoardAsync(Token);
        Settle(window);

        Assert.False(hub.IsSettingsOpen);
        Assert.True(hub.IsEmpty);
        Assert.Empty(hub.Boards);
    }, Board("brd_only", "Only Board"));

    private static ComposedBoardView Board(string id, string name) =>
        new(
            new BoardRowView(id, name, ["Backlog", "To Do", "In Progress", "Done"], "jthorare/agentic-workflow", AutoMove: false),
            Cards: [],
            PrOnly: [],
            LeftBehind: 0,
            Github: new BoardSourceView("github", Usable: true, LastCode: null));
}

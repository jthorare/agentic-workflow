using System.Globalization;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A board of 120 cards in 6 columns on the screen, read again after one card changed: the other cards and agent rows keep their controls, and the screen's thread is free again soon (issue 5742).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardLargeRefreshTests
{
    private const int Tries = 10;

    private static readonly Uri _url = new("http://127.0.0.1:7410/");
    private static readonly string[] _columns = ["Backlog", "To Do", "In Progress", "In Review", "Drafts", "Done"];

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // every card has an agent, so each one is also a row under LIVE AGENTS
    private static ComposedBoardView Large(string title = "Card", string column = "Backlog")
    {
        var first = BoardSamples.Card("crd_0", column, title, sessions: 1);
        var others = Enumerable.Range(1, 119).Select(static i => BoardSamples.Card(string.Create(CultureInfo.InvariantCulture, $"crd_{i}"), _columns[i % _columns.Length], "Card", sessions: 1));
        var row = new BoardRowView("brd_1", "Engineering", _columns, "acme/app");
        return BoardSamples.Board([first, .. others], [], leftBehind: 0, BoardSamples.Github) with { Board = row };
    }

    private async Task OnBoard(Func<Window, BoardHubViewModel, Task> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardLargeRefreshTests).Assembly).Dispatch(async () =>
        {
            _server.SeedBoards(Large());
            using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: new FakeTimeProvider(BoardSamples.Noon));
            await hub.Refresh(_url, Token);
            var window = new Window { Content = new BoardView { DataContext = hub }, Width = 1600, Height = 1000 };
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

    private async Task Read(Window window, BoardHubViewModel hub, ComposedBoardView board)
    {
        _server.SeedBoards(board);
        await hub.Refresh(_url, Token);
        Settle(window);
    }

    // the controls that draw the other cards and their agent rows
    private static HashSet<Control> Others(Window window) =>
        [.. window.GetVisualDescendants().OfType<Control>().Where(static c => c.DataContext is BoardCardViewModel { Id: not "crd_0" } or BoardAgentEntry { CardId: not "crd_0" })];

    [Fact]
    public Task A_new_title_builds_no_control_again() => OnBoard(async (window, hub) =>
    {
        var before = Others(window);

        await Read(window, hub, Large("Renamed"));

        Assert.NotEmpty(before);
        Assert.Subset(before, Others(window));
    });

    [Fact]
    public Task A_card_that_goes_to_the_last_column_leaves_the_other_agents_rows_alone() => OnBoard(async (window, hub) =>
    {
        var rows = Rows(window);

        await Read(window, hub, Large(column: "Done"));

        Assert.Equal(119, rows.Count);
        Assert.Equal("Done", hub.Columns.Single(static c => c.All.Any(static card => string.Equals(card.Id, "crd_0", StringComparison.Ordinal))).Key);
        Assert.True(rows.SetEquals(Rows(window)));

        static HashSet<ContentPresenter> Rows(Window window) =>
            [.. window.GetVisualDescendants().OfType<ContentPresenter>().Where(static c => c.Content is BoardAgentEntry { CardId: not "crd_0" })];
    });

    // The best of some tries: a busy computer makes any one of them slow, and no try is quicker than the work itself.
    [Fact]
    public Task One_changed_card_holds_the_screens_thread_for_less_than_50_ms() => OnBoard(async (window, hub) =>
    {
        var best = TimeSpan.MaxValue;
        for (var i = 0; i < Tries; i++)
        {
            _server.SeedBoards(Large(string.Create(CultureInfo.InvariantCulture, $"Title {i}")));
            var from = TimeProvider.System.GetTimestamp();
            await hub.Refresh(_url, Token);
            Settle(window);
            var took = TimeProvider.System.GetElapsedTime(from);
            best = took < best ? took : best;
        }

        Assert.InRange(best.TotalMilliseconds, 0, 50);
    });
}

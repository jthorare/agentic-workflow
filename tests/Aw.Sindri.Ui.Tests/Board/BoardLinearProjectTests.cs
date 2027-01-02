using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>UI tests for Issue #5524 Slice 1: Linear project picker in "+ Add board", header project badge + "Sync Linear" button, and "Create board" from Projects sheet.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardLinearProjectTests
{
    private static readonly Uri _api = new("http://127.0.0.1:7410/");
    private const string CheckoutKey = "linear:project/00000000-0000-4000-8000-000000000001";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Add_board_picker_loads_linear_projects_autofills_blank_name_and_creates_linked_board()
    {
        var server = new FakeSindriApi();
        server.SeedBoards(new ComposedBoardView(new BoardRowView("brd_1", "Manual", ["To Do", "In Progress", "Drafts", "In Review", "Done"]), [], [], LeftBehind: 0, Github: new BoardSourceView("github", Usable: true, LastSync: null, LastCode: null)));
        var hub = new BoardHubViewModel(server, new Preferences(new InMemoryPreferencesStore()));
        await hub.Refresh(_api, Token);

        await hub.LoadLinearProjects(Token);

        Assert.Equal(Labels.BoardProjectNone, hub.ProjectChoices[0].Label);
        var checkout = Assert.Single(hub.ProjectChoices, c => c.Name == "Checkout rewrite");
        hub.NewBoardName = string.Empty;
        hub.SelectedNewBoardProject = checkout;
        Assert.Equal("Checkout rewrite", hub.NewBoardName);

        await hub.SubmitAddBoard(Token);

        Assert.Contains(server.BoardCallLog, c => c.StartsWith("create-board Checkout rewrite|", StringComparison.Ordinal));
        Assert.True(hub.HasProjectLink);
        Assert.Contains("Checkout rewrite", hub.ProjectPillText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sync_linear_button_calls_route_shows_status_and_refreshes_board()
    {
        var server = new FakeSindriApi
        {
            SyncLinearResult = new SyncBoardLinearResult("brd_lin", CheckoutKey, Added: 4, Updated: 0, Skipped: 0, Total: 4),
        };
        var row = new BoardRowView("brd_lin", "Checkout rewrite", ["To Do", "In Progress", "Drafts", "In Review", "Done"], Repo: null, ProjectKey: CheckoutKey);
        server.SeedBoards(new ComposedBoardView(row, [], [], LeftBehind: 0, Github: new BoardSourceView("github", Usable: true, LastSync: null, LastCode: null)));
        var hub = new BoardHubViewModel(server, new Preferences(new InMemoryPreferencesStore()));
        await hub.Refresh(_api, Token);
        await hub.LoadLinearProjects(Token);

        Assert.True(hub.HasProjectLink);
        Assert.Equal("Linear · Checkout rewrite", hub.ProjectPillText);

        await hub.SyncLinear(Token);

        Assert.Contains("sync-linear brd_lin", server.BoardCallLog, StringComparer.Ordinal);
        Assert.Equal("Synced 4 issues from Checkout rewrite", hub.SyncStatusText);
        Assert.True(hub.HasSyncStatus);
    }

    [Fact]
    public Task Project_sheet_create_board_creates_linked_board_and_navigates_to_work_board() => UiThread.Run(async () =>
    {
        var records = new InMemoryEndpointRecords();
        records.Write(A.Record());
        var server = new FakeSindriApi { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };
        server.ProjectAnswers[CheckoutKey] = new RouteAnswer(
            HttpStatusCode.OK,
            GoldenFiles.Api("projects-id", "attached")
                .Replace("prj_00000000000000000000000008", CheckoutKey, StringComparison.Ordinal)
                .Replace("\"origin\": \"attached\"", "\"origin\": \"led\"", StringComparison.Ordinal)
                .Replace("\"name\": \"Mobile app\"", "\"name\": \"Checkout rewrite\"", StringComparison.Ordinal));

        var shell = new ShellViewModel(records, server, new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        for (var i = 0; i < 400 && shell.State != ShellState.Normal; i++)
        {
            await Task.Delay(5, Token);
        }

        shell.Navigate(new DeepLink(DeepLinkKind.Project, Uri.EscapeDataString(CheckoutKey)));
        for (var i = 0; i < 400 && !shell.ProjectSheet.IsShown; i++)
        {
            await Task.Delay(5, Token);
        }

        Assert.True(shell.ProjectSheet.CanCreateBoard);
        await shell.ProjectSheet.CreateBoard(Token);

        Assert.False(shell.IsSheetOpen);
        Assert.Equal(PageId.Work, shell.CurrentPage);
        Assert.True(shell.Board.IsBoard);
        Assert.Contains($"create-board Checkout rewrite|{CheckoutKey}", server.BoardCallLog, StringComparer.Ordinal);
    }, Token);
}

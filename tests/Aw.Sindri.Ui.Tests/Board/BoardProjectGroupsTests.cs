using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>UI ViewModel tests for collapsible Linear project grouping on the board (issue 5253).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardProjectGroupsTests
{
    private const string KeyA = "linear:project/11111111-1111-4111-8111-111111111111";
    private const string KeyB = "linear:project/22222222-2222-4222-8222-222222222222";
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();
    private readonly InMemoryPreferencesStore _store = new();
    private readonly FakeLauncher _launcher = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Grouping_by_project_keeps_same_named_projects_separate_shows_ungrouped_and_preserves_card_identity()
    {
        _server.SeedBoards(GroupedBoard(stale: false));
        var hub = new BoardHubViewModel(_server, new Preferences(_store), _launcher);
        await hub.Refresh(_url, Token);
        var flatCard = hub.Columns.SelectMany(static c => c.All).Single(static c => string.Equals(c.Id, "crd_1", StringComparison.Ordinal));

        hub.ToggleGroupByProject();

        Assert.True(hub.IsGroupedByProject);
        Assert.Equal((false, true), (hub.ShowsFlatColumns, hub.ShowsProjectGroups));
        Assert.Equal(3, hub.ProjectGroups.Count);
        string?[] expectedKeys = [KeyA, KeyB, null];
        Assert.Equal(expectedKeys, [.. hub.ProjectGroups.Select(static g => g.ProjectKey)], StringComparer.Ordinal);
        Assert.NotEqual(hub.ProjectGroups[0].DisplayName, hub.ProjectGroups[1].DisplayName);
        Assert.True(hub.ProjectGroups[2].IsUngrouped);
        Assert.Same(flatCard, Assert.Single(hub.ProjectGroups[0].Cards));
    }

    [Fact]
    public async Task A_grouped_board_with_no_card_shows_its_columns()
    {
        _server.SeedBoards(new ComposedBoardView(BoardSamples.Row, [], [], LeftBehind: 0, BoardSamples.Github, ProjectGroups: new BoardProjectGroupingView([], Stale: false)));
        using var hub = new BoardHubViewModel(_server, new Preferences(_store), _launcher);
        await hub.Refresh(_url, Token);

        hub.SetGroupByProject(on: true);

        Assert.Equal((true, false), (hub.ShowsFlatColumns, hub.ShowsProjectGroups));
    }

    [Fact]
    public async Task Toggling_grouping_off_and_on_preserves_cards_selection_saved_filters_and_expansion_state()
    {
        _server.SeedBoards(GroupedBoard(stale: false));
        var hub = new BoardHubViewModel(_server, new Preferences(_store), _launcher);
        await hub.Refresh(_url, Token);
        hub.SetGroupByProject(on: true);
        hub.ToggleProjectGroup(KeyA);
        hub.FilterQuery = "Checkout";
        var card = hub.ProjectGroups[1].Cards[0];
        hub.SelectCard(card);

        hub.SetGroupByProject(on: false);
        Assert.Equal((false, "Checkout", card), (hub.IsGroupedByProject, hub.FilterQuery, hub.SelectedCard));

        hub.SetGroupByProject(on: true);
        Assert.True(hub.ProjectGroups[0].IsCollapsed);
        Assert.False(hub.ProjectGroups[1].IsCollapsed);
        Assert.Equal("Checkout", hub.FilterQuery);
        Assert.Same(card, hub.SelectedCard);
    }

    [Fact]
    public async Task Expansion_state_and_toggle_persist_in_preferences_and_survive_refresh_with_moved_issue_and_reopened_sibling()
    {
        var prefs = new Preferences(_store);
        _server.SeedBoards(GroupedBoard(stale: false));
        var hub = new BoardHubViewModel(_server, prefs, _launcher);
        await hub.Refresh(_url, Token);
        hub.SetGroupByProject(on: true);
        hub.ToggleProjectGroup(KeyB);
        await prefs.Flush();

        var reloaded = new BoardHubViewModel(_server, new Preferences(_store), _launcher);
        await reloaded.Restore(Token);
        await reloaded.Refresh(_url, Token);
        Assert.True(reloaded.IsGroupedByProject);
        Assert.False(reloaded.ProjectGroups[0].IsCollapsed);
        Assert.True(reloaded.ProjectGroups[1].IsCollapsed);

        var movedCard = BoardSamples.Card("crd_1", "In Progress", "Checkout API", BoardSamples.Pr(10, "Checkout API"), issue: "ENG-1");
        _server.SeedBoards(new ComposedBoardView(BoardSamples.Row, [movedCard, BoardSamples.Card("crd_2", "In Progress", "Checkout UI", issue: "ENG-2")], [BoardSamples.PrOnly(BoardSamples.Pr(42, "Unlinked PR"))], LeftBehind: 0, BoardSamples.Github, ProjectGroups: new BoardProjectGroupingView([new BoardProjectGroupView(KeyB, "Checkout", ["crd_1", "crd_2"], [], OpenCards: 2, DoneCards: 0, MergedPrs: 0, BlockedDecisions: 1, ProofGaps: 0, OutstandingRequirements: 3), new BoardProjectGroupView(Key: null, Name: null, [], ["acme/app#42"], OpenCards: 1, DoneCards: 0, MergedPrs: 0, BlockedDecisions: 0)], Stale: false)));
        await reloaded.Refresh(_url, Token);

        Assert.Equal(2, reloaded.ProjectGroups.Count);
        Assert.True(reloaded.ProjectGroups[0].IsCollapsed);
        Assert.Equal((2, 0, 0), (reloaded.ProjectGroups[0].OpenCards, reloaded.ProjectGroups[0].DoneCards, reloaded.ProjectGroups[0].MergedPrs));
    }

    [Fact]
    public async Task Stale_project_data_is_flagged_and_blockers_are_separate_from_merged_pr_counts()
    {
        _server.SeedBoards(GroupedBoard(stale: true));
        var hub = new BoardHubViewModel(_server, new Preferences(_store), _launcher);
        await hub.Refresh(_url, Token);
        hub.SetGroupByProject(on: true);

        Assert.True(hub.IsProjectDataStale);
        Assert.Contains("SND-INDEX-401", hub.ProjectDataStaleText, StringComparison.Ordinal);
        var group = hub.ProjectGroups[0];
        Assert.Equal((1, 1, 1, 2, 1, 5), (group.OpenCards, group.DoneCards, group.MergedPrs, group.BlockedDecisions, group.ProofGaps, group.OutstandingRequirements));
        Assert.Contains(group.Chips, static c => c.Text.Contains("blocked", StringComparison.OrdinalIgnoreCase) && c.IsWaiting);
        Assert.Contains(group.Chips, static c => c.Text.Contains("merged", StringComparison.OrdinalIgnoreCase) && c.IsOk);
        Assert.Contains(group.Chips, static c => c.Text.Contains("proof gap", StringComparison.OrdinalIgnoreCase) && c.IsError);
    }

    [Fact]
    public void Board_group_preferences_round_trip_through_preferences_json()
    {
        const string json = """{"version":1,"boardGroups":{"byProject":true,"folded":["brd_1|linear:project/p1"," ","brd_1|linear:project/p1"]}}""";
        var read = PreferencesJson.Read(System.Text.Encoding.UTF8.GetBytes(json));
        var again = PreferencesJson.Read(PreferencesJson.Write(read));

        Assert.True(read.BoardGroups?.ByProject);
        string[] expectedFolded = ["brd_1|linear:project/p1"];
        Assert.Equal(expectedFolded, read.BoardGroups?.Folded ?? [], StringComparer.Ordinal);
        Assert.Equal(read, again);
    }

    private static ComposedBoardView GroupedBoard(bool stale) => new(
        BoardSamples.Row,
        [
            BoardSamples.Card("crd_1", "Done", "Checkout API", BoardSamples.Pr(10, "Checkout API"), issue: "ENG-1"),
            BoardSamples.Card("crd_2", "In Progress", "Checkout UI", issue: "ENG-2"),
            BoardSamples.Card("crd_3", "To Do", "Local chore"),
        ],
        [BoardSamples.PrOnly(BoardSamples.Pr(42, "Unlinked PR"))],
        LeftBehind: 0,
        BoardSamples.Github,
        ProjectGroups: new BoardProjectGroupingView(
            [
                new BoardProjectGroupView(KeyA, "Checkout", ["crd_1"], [], OpenCards: 1, DoneCards: 1, MergedPrs: 1, BlockedDecisions: 2, ProofGaps: 1, OutstandingRequirements: 5, Url: "https://linear.app/acme/project/checkout-a"),
                new BoardProjectGroupView(KeyB, "Checkout", ["crd_2"], [], OpenCards: 1, DoneCards: 0, MergedPrs: 0, BlockedDecisions: 0, ProofGaps: 0, OutstandingRequirements: 2, Url: "https://linear.app/acme/project/checkout-b"),
                new BoardProjectGroupView(Key: null, Name: null, ["crd_3"], ["acme/app#42"], OpenCards: 2, DoneCards: 0, MergedPrs: 0, BlockedDecisions: 0),
            ],
            Stale: stale,
            StaleReason: stale ? "Linear sync failing (SND-INDEX-401)" : null));
}

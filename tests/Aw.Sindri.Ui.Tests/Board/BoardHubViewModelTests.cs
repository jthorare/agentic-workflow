using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>
/// Work's board (boards spec PR 4, D14): the Board | List switcher and its rollback flag, the columns and cards of the first board, the "PRs left behind (N)" pill that
/// filters to the open-PR radar, the buckets beside it, the call to action when no GitHub source can be used, and the empty and failed states.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class BoardHubViewModelTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();
    private readonly InMemoryPreferencesStore _store = new();
    private readonly FakeLauncher _launcher = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private BoardHubViewModel Hub() => new(_server, new Preferences(_store), _launcher);

    private async Task<BoardHubViewModel> Shown(ComposedBoardView? board = null)
    {
        _server.SeedBoards(board ?? BoardSamples.Typical);
        var hub = Hub();
        await hub.Refresh(_url, Token);
        return hub;
    }

    [Fact]
    public void Work_opens_on_the_list_with_the_switcher_there()
    {
        var hub = Hub();

        Assert.Equal((true, false, true), (hub.IsEnabled, hub.IsBoard, hub.IsList));
    }

    [Fact]
    public void The_switcher_picks_the_board_and_V_flips_it_back()
    {
        var hub = Hub();

        hub.Choose(board: true);
        var onBoard = (hub.IsBoard, hub.IsList);
        hub.Toggle();

        Assert.Equal(((true, false), false), (onBoard, hub.IsBoard));
    }

    [Theory]
    [InlineData("Right", UiPreferences.BoardLayout, UiPreferences.ListLayout)]
    [InlineData("Right", UiPreferences.ListLayout, UiPreferences.WallLayout)]
    [InlineData("Right", UiPreferences.WallLayout, UiPreferences.BoardLayout)]
    [InlineData("Left", UiPreferences.BoardLayout, UiPreferences.WallLayout)]
    [InlineData("Home", UiPreferences.WallLayout, UiPreferences.BoardLayout)]
    [InlineData("End", UiPreferences.BoardLayout, UiPreferences.WallLayout)]
    public void The_arrow_keys_Home_and_End_move_between_Board_List_and_Wall(string key, string startsOn, string endsOn)
    {
        var hub = Hub();
        hub.ChooseLayout(startsOn);

        var handled = hub.MoveTab(key);
        var actual = hub.IsBoard ? UiPreferences.BoardLayout : hub.IsWall ? UiPreferences.WallLayout : UiPreferences.ListLayout;

        Assert.Equal((true, endsOn), (handled, actual));
    }

    [Fact]
    public async Task The_pick_is_remembered_and_read_back_on_the_next_start()
    {
        var prefs = new Preferences(_store);
        new BoardHubViewModel(_server, prefs).Choose(board: true);
        await prefs.Flush();

        var next = Hub();
        await next.Restore(Token);

        Assert.Equal((UiPreferences.BoardLayout, true), ((await new Preferences(_store).Load(Token)).WorkLayout, next.IsBoard));
    }

    [Fact]
    public async Task With_the_flag_off_there_is_no_switcher_and_Work_stays_the_list()
    {
        await new Preferences(_store).Update(p => p with { BoardHubEnabled = false, WorkLayout = UiPreferences.BoardLayout });
        var hub = Hub();
        await hub.Restore(Token);

        hub.Choose(board: true);
        hub.Toggle();

        Assert.Equal((false, false, true), (hub.IsEnabled, hub.IsBoard, hub.IsList));
    }

    [Theory]
    [InlineData("""{"version":1}""", true, UiPreferences.ListLayout)]                                     // a file from before the board: the flag is on
    [InlineData("""{"version":1,"boardHubEnabled":false,"workLayout":"board"}""", false, UiPreferences.BoardLayout)]
    [InlineData("""{"version":1,"workLayout":"wall"}""", true, UiPreferences.WallLayout)]                 // Live Wall is remembered when enabled
    [InlineData("""{"version":1,"wallViewEnabled":false,"workLayout":"wall"}""", true, UiPreferences.ListLayout)]   // rollback flag off falls back to list
    [InlineData("""{"version":1,"workLayout":"unknown"}""", true, UiPreferences.ListLayout)]              // an unknown layout reads as the list
    public void The_flag_and_the_pick_are_kept_in_preferences_json(string file, bool enabled, string layout)
    {
        var read = PreferencesJson.Read(System.Text.Encoding.UTF8.GetBytes(file));
        var again = PreferencesJson.Read(PreferencesJson.Write(read));

        Assert.Equal((enabled, layout, enabled, layout), (read.BoardHubEnabled, read.WorkLayout, again.BoardHubEnabled, again.WorkLayout));
    }

    [Fact]
    public async Task The_board_shows_its_columns_in_order_then_the_columns_only_cards_name()
    {
        var hub = await Shown();

        Assert.Equal(["Backlog", "In Progress", "In Review", "Done", "Drafts"], hub.Columns.Select(c => c.Name), StringComparer.Ordinal);
        Assert.Equal(["1", "1", "6", "0", "1"], hub.Columns.Select(c => c.CountText), StringComparer.Ordinal);
        Assert.Equal((true, false, false, "Engineering", "9 cards", "7 PR only"), (hub.HasBoard, hub.IsEmpty, hub.IsReading, hub.BoardName, hub.CardsText, hub.PrOnlyText));
        Assert.Equal(["list", "get brd_1", "list-bindings brd_1"], _server.BoardCallLog);
    }

    [Fact]
    public async Task A_column_takes_its_accent_from_what_it_is_for()
    {
        var hub = await Shown();

        Assert.Equal(["In Review"], hub.Columns.Where(c => c.IsReview).Select(c => c.Name), StringComparer.Ordinal);
        Assert.Equal(["Drafts"], hub.Columns.Where(c => c.IsDrafts).Select(c => c.Name), StringComparer.Ordinal);
        Assert.Equal(["Done"], hub.Columns.Where(c => c.IsDone).Select(c => c.Name), StringComparer.Ordinal);
        Assert.Equal("In Review, 6 cards", hub.Columns[2].AccessibleName);
    }

    [Fact]
    public async Task The_pill_shows_the_served_count_and_filters_the_board_to_the_PRs_left_behind()
    {
        var hub = await Shown();
        var before = (hub.LeftBehindText, hub.IsRadarOn, hub.IsRadarMuted, hub.VisibleCards);

        hub.ToggleRadar();

        Assert.Equal(("PRs left behind (5)", false, false, 9), before);
        Assert.Equal((true, 5, "PRs left behind (5), filter on"), (hub.IsRadarOn, hub.VisibleCards, hub.LeftBehindName));
        Assert.Equal(hub.LeftBehind, hub.VisibleCards);   // the filter shows exactly the PRs the count names
        Assert.All(hub.Columns.SelectMany(c => c.Cards), card => Assert.True(card.IsLeftBehind));
        Assert.Equal(["0", "0", "5", "0", "0"], hub.Columns.Select(c => c.CountText), StringComparer.Ordinal);   // the hands-off card's failing PR and the draft are not left behind
    }

    [Fact]
    public async Task Turning_the_pill_off_shows_every_card_again()
    {
        var hub = await Shown();

        hub.ToggleRadar();
        hub.ToggleRadar();

        Assert.Equal((false, 9, "PRs left behind (5), filter off"), (hub.IsRadarOn, hub.VisibleCards, hub.LeftBehindName));
    }

    [Fact]
    public async Task The_filter_stays_on_across_a_refresh_that_changes_the_board()
    {
        var hub = await Shown();
        hub.ToggleRadar();

        _server.SeedBoards(BoardSamples.Board([], [BoardSamples.PrOnly(BoardSamples.Pr(42, radar: "ready_merge", review: "approved")), BoardSamples.PrOnly(BoardSamples.Pr(47, "Fresh work"))], leftBehind: 1, BoardSamples.Github));
        await hub.Refresh(_url, Token);

        Assert.Equal((true, 1, "PRs left behind (1)"), (hub.IsRadarOn, hub.VisibleCards, hub.LeftBehindText));
    }

    [Fact]
    public async Task The_strip_names_each_bucket_that_holds_a_PR_with_its_count_and_icon()
    {
        var hub = await Shown();

        Assert.Equal(["Ready to merge 1", "Review waiting 1", "CI failing 1", "Conflicts 1", "Stale > 24h 1"], hub.Buckets.Select(b => b.Text), StringComparer.Ordinal);
        Assert.All(hub.Buckets, b => Assert.True(b.HasGlyph));   // never colour alone
    }

    [Fact]
    public async Task With_no_PR_left_behind_the_pill_is_quiet_and_the_filter_says_so()
    {
        var hub = await Shown(BoardSamples.Board([], [BoardSamples.PrOnly(BoardSamples.Pr(47, "Fresh work"))], leftBehind: 0, BoardSamples.Github));

        hub.ToggleRadar();

        Assert.Equal(("PRs left behind (0)", true, true, Labels.BoardRadarEmpty), (hub.LeftBehindText, hub.IsRadarMuted, hub.ShowsRadarEmpty, hub.RadarEmptyText));
        Assert.Empty(hub.Buckets);
    }

    [Fact]
    public async Task Without_a_GitHub_source_the_call_to_action_takes_the_pills_place()
    {
        var hub = await Shown(BoardSamples.Board([BoardSamples.Card("crd_1", "Backlog", "Plan the quarter")], [], leftBehind: 0, github: null));
        var asked = 0;
        hub.ConnectRequested += (_, _) => asked++;

        hub.RequestConnect();

        Assert.Equal((true, "Connect GitHub for PR Radar", false, 1), (hub.ShowsConnect, hub.ConnectText, hub.HasSourceText, asked));
    }

    [Theory]
    [InlineData("SND-INDEX-401", "GitHub isn't syncing (SND-INDEX-401). The radar may be out of date.")]
    [InlineData(null, "GitHub hasn't synced yet. The radar may be out of date.")]
    public async Task A_GitHub_source_that_cant_be_used_shows_the_call_to_action_and_why(string? code, string line)
    {
        var hub = await Shown(BoardSamples.Board([], [], leftBehind: 0, new BoardSourceView("github", Usable: false, LastSync: null, code)));

        Assert.Equal((true, line), (hub.ShowsConnect, hub.SourceText));
    }

    [Fact]
    public async Task A_usable_GitHub_source_shows_the_pill()
    {
        var hub = await Shown();

        Assert.Equal((false, false), (hub.ShowsConnect, hub.HasSourceText));
    }

    [Fact]
    public async Task With_no_board_the_page_says_so()
    {
        var hub = Hub();

        await hub.Refresh(_url, Token);

        Assert.Equal((true, false, false, false, Labels.BoardNone), (hub.IsEmpty, hub.HasBoard, hub.IsFailed, hub.IsReading, hub.EmptyText));
        Assert.Equal(["list"], _server.BoardCallLog);
    }

    [Fact]
    public async Task A_first_read_that_fails_is_the_page_and_Try_again_reads_it()
    {
        _server.SeedBoards(BoardSamples.Typical);
        _server.BoardsError = new Error("SND-UI-002", ErrorKind.Unavailable, "no answer");
        var hub = Hub();
        await hub.Refresh(_url, Token);
        var failed = (hub.IsFailed, hub.HasBoard, hub.IsStale, hub.FailedText);

        _server.BoardsError = null;
        await hub.Retry(Token);

        Assert.Equal((true, false, false, "Couldn't read the board just now. No answer · SND-UI-002"), failed);
        Assert.Equal((false, true, string.Empty), (hub.IsFailed, hub.HasBoard, hub.FailedText));
    }

    [Fact]
    public async Task A_later_read_that_fails_keeps_the_cards_and_marks_them_stale()
    {
        var hub = await Shown();

        _server.BoardsError = new Error("SND-API-011", ErrorKind.Unavailable, "views behind");
        await hub.Refresh(_url, Token);

        Assert.Equal((false, true, true, 9), (hub.IsFailed, hub.HasBoard, hub.IsStale, hub.VisibleCards));
    }

    [Fact]
    public async Task A_refresh_that_changes_nothing_keeps_the_same_cards()
    {
        var hub = await Shown();
        var first = hub.Columns[2].Cards[0];

        await hub.Refresh(_url, Token);

        Assert.Same(first, hub.Columns[2].Cards[0]);   // an open popover and the focus stay through an event that didn't touch the board
    }

    [Fact]
    public async Task The_board_reads_only_while_it_is_shown()
    {
        _server.SeedBoards(BoardSamples.Typical);
        var hub = Hub();

        await hub.Connected(_url, Token);
        var hidden = _server.BoardCallLog.Count;
        hub.SetShown(shown: true);
        await hub.CatchUp;

        Assert.Equal((0, true), (hidden, hub.HasBoard));
    }

    [Fact]
    public async Task Open_in_Rex_on_a_card_calls_the_focus_route_with_its_block()
    {
        var hub = await Shown();
        var card = hub.Columns[2].Cards.Single(c => c.CanOpenInRex);

        await card.OpenInRex(Token);

        Assert.Equal("focus blk_42", _server.BoardCallLog[^1]);
    }

    [Fact]
    public async Task A_PR_link_the_system_refuses_shows_the_link_to_copy_on_the_board()
    {
        _launcher.Refuse = true;
        var hub = await Shown(BoardSamples.Board([], [BoardSamples.PrOnly(BoardSamples.Pr(42))], leftBehind: 0, BoardSamples.Github));
        var card = hub.Columns.SelectMany(c => c.Cards).Single(c => c.CanOpenLink);

        var opened = await card.OpenLink(Token);

        Assert.Equal((false, true, Labels.LaunchFailed("https://github.com/acme/app/pull/42")), (opened, hub.LinkLaunch.Failed, hub.LinkLaunch.FailedText));
    }

    [Fact]
    public async Task Without_a_launcher_a_PR_link_opens_nothing_and_shows_no_refusal()
    {
        _server.SeedBoards(BoardSamples.Board([], [BoardSamples.PrOnly(BoardSamples.Pr(42))], leftBehind: 0, BoardSamples.Github));
        var hub = new BoardHubViewModel(_server, new Preferences(_store));
        await hub.Refresh(_url, Token);
        var card = hub.Columns.SelectMany(c => c.Cards).Single(c => c.CanOpenLink);

        var opened = await card.OpenLink(Token);

        Assert.Equal((false, false), (opened, hub.LinkLaunch.Failed));
    }

    [Fact]
    public async Task The_PR_only_cards_come_after_the_stored_ones_and_none_can_be_dragged()
    {
        var hub = await Shown(BoardSamples.Board([BoardSamples.Card("crd_9", "In Review", "Stored")], [BoardSamples.PrOnly(BoardSamples.Pr(42))], leftBehind: 0, BoardSamples.Github));

        var review = hub.Columns.Single(c => c.IsReview).Cards;

        Assert.Equal([("crd_9", true), ("acme/app#42", false)], review.Select(c => (c.Id, c.IsDraggable)));
    }

    [Fact]
    public async Task Live_session_cards_render_in_In_Progress_populate_Live_Agents_sidebar_and_select_into_detail()
    {
        const string blk1 = "block:01a285c6-dc87-7b00-937d-435834b3d14d";
        const string blk2 = "block:01a285c6-dc87-7b00-937d-435834b3d14e";
        const string blk3 = "block:01a285c6-dc87-7b00-937d-435834b3d14f";
        var board = new ComposedBoardView(
            BoardSamples.Row,
            [],
            [],
            LeftBehind: 0,
            BoardSamples.Github,
            [
                new BoardSessionOnlyCardView("sess:claude-code/s1", "In Progress", "census input capped at 100", "FRN-8943", "claude-code", "asking", ["claude-code/s1"], [blk1]),
                new BoardSessionOnlyCardView("sess:antigravity/s2", "In Progress", "fix board sidebar", IssueKey: null, "antigravity", "running", ["antigravity/s2"], [blk2]),
                new BoardSessionOnlyCardView("sess:cursor/s3", "In Progress", "docs cleanup", IssueKey: null, "cursor", "idle", ["cursor/s3"], [blk3]),
            ]);

        var hub = await Shown(board);

        var inProgress = hub.Columns.Single(static c => c.IsInProgress).Cards;
        Assert.Equal(3, inProgress.Count);
        Assert.All(inProgress, static c => Assert.True(c.IsSessionOnly && !c.IsDraggable && c.CanOpenInRex));
        Assert.Equal((1, 1, 3, true), (hub.RunningCount, hub.NeedsYouCount, hub.SidebarAgents.Count, hub.HasSidebarAgents));
        Assert.Equal(
            [("FRN-8943 census input capped at 100", "Waiting · Open Rex"), ("fix board sidebar", $"Running · {blk2}"), ("docs cleanup", $"Idle · {blk3}")],
            hub.SidebarAgents.Select(static a => (a.Headline, a.StatusText)));

        hub.SelectAgentEntry(hub.SidebarAgents[0]);
        Assert.Equal("sess:claude-code/s1", hub.SelectedCard?.Id);
        Assert.True(hub.HasSelectedCard);
    }
}

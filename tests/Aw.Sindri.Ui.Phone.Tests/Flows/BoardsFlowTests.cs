using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;
using Microsoft.Extensions.Time.Testing;

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

[Trait("Lane", "unit")]
public sealed class BoardsFlowTests : IDisposable
{
    private const string Row = """{"id":"brd_1","name":"Sprint","columns":["To Do","In Progress"],"autoMove":false}""";
    private const string List = $$"""{"boards":[{{Row}}]}""";
    private const string Board = $$$"""
        {"boards":null,"board":{"board":{{{Row}}},"cards":[{"card":{"id":"card_1","column":"In Progress","title":"Fix the thing","issueKey":"AW-1","version":3},
        "pr":{"pr":"o/r#2","title":"x","author":null,"url":null,"draft":false,"review":null,"ci":"fail","conflict":null,"updatedAt":"2026-01-01T00:00:00Z"}}],"prOnly":[],"leftBehind":0}}
        """;

    // one stored card and one PR with no card are left behind; the card the owner took out of automation isn't listed
    private const string Radar = $$$"""
        {"boards":null,"board":{"board":{{{Row}}},"cards":[
        {"card":{"id":"card_1","column":"In Progress","title":"Fix the thing","version":3},
        "pr":{"pr":"o/r#2","title":"x","author":null,"url":null,"draft":false,"review":null,"ci":"fail","conflict":null,"updatedAt":"2026-01-01T00:00:00Z","radar":"ci_failing_idle"}},
        {"card":{"id":"card_2","column":"In Progress","title":"Mine to watch","handsOff":true,"version":1},
        "pr":{"pr":"o/r#3","title":"y","author":null,"url":null,"draft":false,"review":null,"ci":null,"conflict":null,"updatedAt":"2026-01-01T00:00:00Z","radar":"stale_idle"}}],
        "prOnly":[{"column":"In Progress","pr":{"pr":"o/r#4","title":"Old one","author":null,"url":null,"draft":false,"review":null,"ci":null,"conflict":null,"updatedAt":"2026-01-01T00:00:00Z","radar":"stale_idle"}}],"leftBehind":2}}
        """;

    private const string InProgress = "\"id\":\"card_1\",\"column\":\"In Progress\"";
    private const string InToDo = "\"id\":\"card_1\",\"column\":\"To Do\"";
    private const string LaterRead = "GET /sindri/boards/brd_2";

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly BoardsViewModel _tab;

    public BoardsFlowTests()
    {
        var secrets = new InMemoryLinkSecrets(new FakeStepGate());
        var computer = ComputerId.Create("studio").Value;
        _http = new HttpClient(_sindri);
        _tab = new BoardsViewModel(RemoteSindri.Client(_http, secrets, computer, new FakeTimeProvider(KnownInstants.Epoch)), static () => RemoteSindri.Address(5000));
        _sindri.On("GET /sindri/boards", List);
        _sindri.On("GET /sindri/boards/brd_1", Board);
    }

    public void Dispose() => _http.Dispose();

    [Fact]
    public async Task The_column_shows_its_cards_with_only_what_Sindri_sent()
    {
        await _tab.Load();

        var card = Assert.Single(_tab.Cards);
        Assert.Equal([new("AW-1", PhoneTone.Neutral), new("o/r#2", PhoneTone.Neutral), new PhoneChip("checks fail", PhoneTone.Error)], card.Chips);
        Assert.Equal(["To Do 0", "In Progress 1"], _tab.Columns.Select(static c => c.Label), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("running", "pass", "approved", "agent running:Ok", "checks pass:Ok", "Approved:Ok")]
    [InlineData("failed", "running", "changes_requested", "run failed:Error", "checks running:Primary", "Changes requested:Warning")]
    public async Task Checks_reviews_and_the_agent_are_coloured_labels(string run, string ci, string review, string agent, string checks, string reviewed)
    {
        _sindri.On("GET /sindri/boards/brd_1", Board
            .Replace("\"review\":null,\"ci\":\"fail\"", $"\"review\":\"{review}\",\"ci\":\"{ci}\"", StringComparison.Ordinal)
            .Replace("\"updatedAt\":\"2026-01-01T00:00:00Z\"}", $"\"updatedAt\":\"2026-01-01T00:00:00Z\"}},\"latestRun\":{{\"runId\":\"r1\",\"workflow\":\"w\",\"status\":\"{run}\"}}", StringComparison.Ordinal));

        await _tab.Load();

        Assert.Null(_tab.Problem);
        var chips = Assert.Single(_tab.Cards).Chips;
        var coloured = chips.Where(static c => c.Tone != PhoneTone.Neutral).Select(static c => $"{c.Text}:{c.Tone}");
        Assert.Equal([agent, checks, reviewed], coloured, StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("true", "run stopped")]
    [InlineData("false", "run failed")]    // Done itself started it
    public async Task A_done_card_shows_its_open_pull_request_and_its_run_without_red(string beforeDone, string run)
    {
        _sindri.On("GET /sindri/boards/brd_1", Board
            .Replace("In Progress", "Done", StringComparison.Ordinal)
            .Replace("\"conflict\":null", "\"conflict\":true", StringComparison.Ordinal)
            .Replace("\"updatedAt\":\"2026-01-01T00:00:00Z\"}", "\"updatedAt\":\"2026-01-01T00:00:00Z\"},\"latestRun\":{\"runId\":\"r1\",\"workflow\":\"w\",\"status\":\"failed\",\"beforeDone\":" + beforeDone + "}", StringComparison.Ordinal));
        await _tab.Load();

        await _tab.Columns[1].Open.Run();

        var chips = Assert.Single(_tab.Cards).Chips;
        Assert.Equal(["AW-1", run, "o/r#2", "checks fail", "conflict"], chips.Select(static c => c.Text), StringComparer.Ordinal);
        Assert.All(chips, static c => Assert.Equal(PhoneTone.Neutral, c.Tone));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_late_refresh_cannot_replace_the_board_picked_since(bool failed)
    {
        var other = Row.Replace("brd_1", "brd_2", StringComparison.Ordinal).Replace("Sprint", "Later", StringComparison.Ordinal);
        _sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}},{{other}}]}""");
        _sindri.On("GET /sindri/boards/brd_2", Board.Replace(Row, other, StringComparison.Ordinal).Replace("Fix the thing", "Later task", StringComparison.Ordinal));
        await _tab.Load();
        const string First = "GET /sindri/boards/brd_1";
        var held = _sindri.Hold(First);
        if (failed)
        {
            _sindri.Drop(First);
        }

        var refresh = _tab.Load();
        await _tab.Boards[1].Open.Run();
        held.SetResult();
        await refresh;

        Assert.True(_tab.Boards[1].IsOn);
        Assert.Equal("Later task", Assert.Single(_tab.Cards).Title);
        Assert.Null(_tab.Problem);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_tapped_board_is_marked_at_once_and_one_that_cannot_be_read_gives_the_mark_back(bool lost)
    {
        var other = Row.Replace("brd_1", "brd_2", StringComparison.Ordinal).Replace("Sprint", "Later", StringComparison.Ordinal);
        _sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}},{{other}}]}""");
        const string Second = "GET /sindri/boards/brd_2";
        _sindri.On(Second, Board.Replace(Row, other, StringComparison.Ordinal).Replace("Fix the thing", "Later task", StringComparison.Ordinal));
        await _tab.Load();
        var held = _sindri.Hold(Second);
        if (lost)
        {
            _sindri.Drop(Second);
        }

        var picked = _tab.Boards[1].Open.Run();

        Assert.Equal([false, true], _tab.Boards.Select(static c => c.IsOn));
        held.SetResult();
        await picked;
        Assert.Equal([lost, !lost], _tab.Boards.Select(static c => c.IsOn));
        Assert.Equal(lost, _tab.Problem is not null);
        Assert.Equal(lost ? "Fix the thing" : "Later task", Assert.Single(_tab.Cards).Title);
    }

    [Fact]
    public async Task A_board_that_cannot_be_read_leaves_the_card_beside_the_list_picked()
    {
        await LoadTwoBoards();
        _tab.Panes.IsWide = true;
        _tab.Panes.Pick("card_2");
        _sindri.Drop(LaterRead);

        await _tab.Boards[1].Open.Run();
        await _tab.Load();

        Assert.Equal("card_2", _tab.Panes.Picked?.Id);
    }

    [Fact]
    public async Task A_card_opened_while_a_tapped_board_is_read_leaves_no_page_behind()
    {
        await LoadTwoBoards();
        var held = _sindri.Hold(LaterRead);
        var picked = _tab.Boards[1].Open.Run();
        _tab.Panes.Pick("card_2");

        held.SetResult();
        await picked;

        Assert.Equal((false, false), (_tab.Panes.IsGone, _tab.Panes.IsPage));
    }

    [Fact]
    public async Task Try_again_after_a_tapped_board_failed_reads_that_board()
    {
        await LoadTwoBoards();
        _sindri.Drop(LaterRead);
        await _tab.Boards[1].Open.Run();
        AnswerLater();

        await _tab.TryAgain.Run();

        Assert.True(_tab.Boards[1].IsOn);
        Assert.Equal("Later task", Assert.Single(_tab.Cards).Title);
    }

    // why: the app runs this by itself, on an event and after a lost read; it must not switch boards without a tap
    [Fact]
    public async Task A_read_by_itself_after_a_tapped_board_failed_keeps_the_board_and_its_picked_card()
    {
        await LoadTwoBoards();
        _tab.Panes.IsWide = true;
        _tab.Panes.Pick("card_2");
        _sindri.Drop(LaterRead);
        await _tab.Boards[1].Open.Run();
        AnswerLater();

        await _tab.Reload.Run();

        Assert.True(_tab.Boards[0].IsOn);
        Assert.Equal("card_2", _tab.Panes.Picked?.Id);
    }

    [Fact]
    public async Task Try_again_still_reads_the_tapped_board_after_a_read_by_itself_failed_too()
    {
        await LoadTwoBoards();
        _sindri.Drop(LaterRead);
        await _tab.Boards[1].Open.Run();
        _sindri.Drop("GET /sindri/boards/brd_1");
        await _tab.Reload.Run();
        AnswerLater();

        await _tab.TryAgain.Run();

        Assert.True(_tab.Boards[1].IsOn);
        Assert.Equal("Later task", Assert.Single(_tab.Cards).Title);
    }

    [Fact]
    public async Task With_nothing_left_behind_there_is_no_pill()
    {
        await _tab.Load();

        Assert.Null(_tab.LeftBehind);
        Assert.Equal(_tab.Columns, _tab.Pills);
    }

    [Fact]
    public async Task The_left_behind_pill_lists_those_PRs_from_every_column_and_a_column_tap_goes_back()
    {
        _sindri.On("GET /sindri/boards/brd_1", Radar);
        await _tab.Load();
        Assert.Equal("PRs left behind 2", _tab.LeftBehind!.Label);
        Assert.Equal(["To Do 0", "In Progress 3", "PRs left behind 2"], _tab.Pills.Select(static c => c.Label), StringComparer.Ordinal);

        await _tab.LeftBehind.Open.Run();

        Assert.Equal(["Fix the thing", "Old one"], _tab.Cards.Select(static c => c.Title), StringComparer.Ordinal);
        Assert.Contains(_tab.Cards[0].Chips, static c => c.Tone == PhoneTone.Error && string.Equals(c.Text, Labels.BoardBucketCi, StringComparison.Ordinal));
        Assert.All(_tab.Cards, static c => Assert.Equal(new PhoneChip("In Progress", PhoneTone.Neutral), c.Chips[0]));
        Assert.True(_tab.LeftBehind!.IsOn);
        Assert.DoesNotContain(_tab.Columns, static c => c.IsOn);

        await _tab.Columns[0].Open.Run();

        Assert.False(_tab.LeftBehind!.IsOn);
        Assert.Equal("To Do is empty", _tab.Empty);

        await _tab.Columns[1].Open.Run();

        Assert.All(_tab.Cards, static c => Assert.DoesNotContain(c.Chips, static chip => string.Equals(chip.Text, "In Progress", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task While_GitHub_does_not_sync_there_is_no_pill_and_the_list_closes()
    {
        _sindri.On("GET /sindri/boards/brd_1", Radar);
        await _tab.Load();
        await _tab.LeftBehind!.Open.Run();
        _sindri.On("GET /sindri/boards/brd_1", Radar.Replace("\"leftBehind\":2", "\"leftBehind\":2,\"github\":{\"source\":\"github\",\"usable\":false,\"lastCode\":\"SND-X-001\"}", StringComparison.Ordinal));

        await _tab.Load();

        Assert.Null(_tab.LeftBehind);
        Assert.Equal(_tab.Columns, _tab.Pills);
        Assert.Equal(Labels.BoardGithubStale("SND-X-001"), _tab.SourceText);
        Assert.Contains(_tab.Columns, static c => c.IsOn);
    }

    [Fact]
    public async Task When_the_last_PR_is_dealt_with_the_list_stays_and_says_so()
    {
        _sindri.On("GET /sindri/boards/brd_1", Radar);
        await _tab.Load();
        await _tab.LeftBehind!.Open.Run();
        _sindri.On("GET /sindri/boards/brd_1", Board);

        await _tab.Load();

        Assert.Empty(_tab.Cards);
        Assert.Equal(Labels.BoardRadarEmpty, _tab.Empty);
        Assert.True(_tab.LeftBehind!.IsOn);
        Assert.DoesNotContain(_tab.Columns, static c => c.IsOn);

        await _tab.LeftBehind.Open.Run();

        Assert.Null(_tab.LeftBehind);
        _ = Assert.Single(_tab.Cards);
    }

    [Fact]
    public async Task A_card_opened_from_the_left_behind_list_leads_back_there_and_says_when_its_PR_moves_on()
    {
        _sindri.On("GET /sindri/boards/brd_1", Radar);
        await _tab.Load();
        await _tab.LeftBehind!.Open.Run();
        _tab.Panes.Pick("card_1");
        Assert.Equal((true, CardLabels.BackToLeftBehind), (_tab.Panes.IsPage, _tab.BackLabel));

        _sindri.On("GET /sindri/boards/brd_1", Board);
        await _tab.Load();

        Assert.Equal((true, CardLabels.NotLeftBehind), (_tab.Panes.IsGone, _tab.Gone));
    }

    [Fact]
    public async Task A_card_moved_from_the_left_behind_list_stays_in_it_until_its_PR_moves_on()
    {
        _sindri.On("GET /sindri/boards/brd_1", Radar);
        await _tab.Load();
        await _tab.LeftBehind!.Open.Run();
        _tab.Panes.Pick("card_1");
        _sindri.On("POST /sindri/board-cards/move", """{"card":{"id":"card_1","column":"To Do","title":"Fix the thing","version":4}}""");
        _sindri.On("GET /sindri/boards/brd_1", Radar.Replace(InProgress, InToDo, StringComparison.Ordinal));

        await _tab.Cards[0].Moves[0].Open.Run();

        Assert.False(_tab.Panes.IsGone);
        Assert.Equal("To Do", _tab.Cards[0].Chips[0].Text);

        _sindri.On("GET /sindri/boards/brd_1", Board);
        await _tab.Load();

        Assert.Equal((true, CardLabels.NotLeftBehind), (_tab.Panes.IsGone, _tab.Gone));
    }

    [Fact]
    public async Task When_the_list_closes_by_itself_the_open_card_stays_in_front()
    {
        var radar = Radar.Replace(InProgress, InToDo, StringComparison.Ordinal);
        _sindri.On("GET /sindri/boards/brd_1", radar);
        await _tab.Load();
        await _tab.LeftBehind!.Open.Run();
        _tab.Panes.Pick("card_1");
        _sindri.On("GET /sindri/boards/brd_1", radar.Replace("\"leftBehind\":2", "\"leftBehind\":2,\"github\":{\"source\":\"github\",\"usable\":false,\"lastCode\":\"SND-X-001\"}", StringComparison.Ordinal));

        await _tab.Load();

        Assert.Null(_tab.LeftBehind);
        Assert.Equal((true, false, "card_1"), (_tab.Panes.IsPage, _tab.Panes.IsGone, _tab.Panes.Picked?.Id));
        Assert.Equal("Back to To Do", _tab.BackLabel);
    }

    [Fact]
    public async Task A_move_whose_connection_drops_is_sent_once()
    {
        await _tab.Load();

        await _tab.Cards[0].Moves[0].Open.Run();

        Assert.Equal(1, _sindri.Calls.Count(static c => c.StartsWith("POST ", StringComparison.Ordinal)));
        Assert.NotNull(_tab.Refused.Text);
    }

    // why: the first move waits for its answer, then for the read after it; a tap in either must not be swallowed without a word
    [Theory]
    [InlineData("POST /sindri/board-cards/move")]
    [InlineData("GET /sindri/boards/brd_1")]
    public async Task A_second_move_while_one_runs_says_to_wait_and_sends_nothing(string slow)
    {
        _sindri.On("GET /sindri/boards/brd_1", Board.Replace("\"In Progress\"]", "\"In Progress\",\"Done\"]", StringComparison.Ordinal));
        _sindri.On("POST /sindri/board-cards/move", """{"card":{"id":"card_1","column":"To Do","title":"Fix the thing","version":4}}""");
        await _tab.Load();
        var moves = Assert.Single(_tab.Cards).Moves;
        var held = _sindri.Hold(slow);
        var first = moves[0].Open.Run();

        await moves[1].Open.Run();

        Assert.Equal(CardLabels.StillMoving, _tab.Refused.Text);
        held.SetResult();
        await first;
        Assert.Equal(1, _sindri.Calls.Count(static c => c.StartsWith("POST ", StringComparison.Ordinal)));
        Assert.Null(_tab.Refused.Text);
    }

    [Fact]
    public async Task Same_title_sessions_keep_their_own_page_when_reordered_or_removed()
    {
        const string First = """{"id":"sess:codex/abc","column":"In Progress","title":"Fix","sessions":["codex/abc"]}""";
        const string Second = """{"id":"sess:codex/def","column":"In Progress","title":"Fix","sessions":["codex/def"]}""";
        const string BoardRead = "GET /sindri/boards/brd_1";
        const string Start = """{"boards":null,"board":{"board":""" + Row + ""","cards":[],"prOnly":[],"leftBehind":0,"sessionOnly":[""";
        _sindri.On(BoardRead, Start + First + "," + Second + "]}}");
        await _tab.Load();
        var first = _tab.Cards[0];
        _tab.Panes.Pick(first.Id);
        await _tab.Reading;

        _sindri.On(BoardRead, Start + Second + "," + First + "]}}");
        await _tab.Load();
        await _tab.Reading;
        Assert.Same(first, _tab.Cards[1]);
        Assert.Same(first, _tab.Panes.Picked);
        Assert.Equal("codex/abc", Assert.Single(first.Facts.Sessions));

        _sindri.On(BoardRead, Start + Second + "]}}");
        await _tab.Load();
        Assert.True(_tab.Panes.IsGone);
        Assert.NotSame(first, Assert.Single(_tab.Cards));
    }

    [Fact]
    public async Task An_empty_column_says_so()
    {
        await _tab.Load();

        await _tab.Columns[0].Open.Run();

        Assert.Equal("To Do is empty", _tab.Empty);
    }

    // two boards: the first with two cards, the second with one
    private async Task LoadTwoBoards()
    {
        var other = Row.Replace("brd_1", "brd_2", StringComparison.Ordinal).Replace("Sprint", "Later", StringComparison.Ordinal);
        _sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}},{{other}}]}""");
        _sindri.On("GET /sindri/boards/brd_1", Board.Replace("],\"prOnly\"", ",{\"card\":{\"id\":\"card_2\",\"column\":\"In Progress\",\"title\":\"Other thing\",\"version\":1}}],\"prOnly\"", StringComparison.Ordinal));
        AnswerLater();
        await _tab.Load();
    }

    private void AnswerLater() => _sindri.On(LaterRead, Board.Replace("brd_1", "brd_2", StringComparison.Ordinal).Replace("Fix the thing", "Later task", StringComparison.Ordinal));
}

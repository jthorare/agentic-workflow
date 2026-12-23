using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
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

    [Fact]
    public async Task A_move_whose_connection_drops_is_sent_once()
    {
        await _tab.Load();

        await _tab.Cards[0].Moves[0].Open.Run();

        Assert.Equal(1, _sindri.Calls.Count(static c => c.StartsWith("POST ", StringComparison.Ordinal)));
        Assert.NotNull(_tab.Refused.Text);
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
}

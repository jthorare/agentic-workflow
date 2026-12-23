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
        Assert.Equal("PRs left behind (2)", _tab.LeftBehind!.Label);
        Assert.Equal(["To Do 0", "In Progress 3", "PRs left behind (2)"], _tab.Pills.Select(static c => c.Label), StringComparer.Ordinal);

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
    public async Task A_move_whose_connection_drops_is_sent_once()
    {
        await _tab.Load();

        await _tab.Cards[0].Moves[0].Open.Run();

        Assert.Equal(1, _sindri.Calls.Count(static c => c.StartsWith("POST ", StringComparison.Ordinal)));
        Assert.NotNull(_tab.Problem);
    }

    [Fact]
    public async Task An_empty_column_says_so()
    {
        await _tab.Load();

        await _tab.Columns[0].Open.Run();

        Assert.Equal("To Do is empty", _tab.Empty);
    }
}

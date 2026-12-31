using System.Threading.Channels;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.ViewModels.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>What a card's terminal shows before its first live frame (issue 5997): its own last picture, dimmed, or an empty pane, and never the picture of the card before it.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardHubLastPictureTests : IDisposable
{
    private const string Ready = """{"t":"ready","v":1,"host":{"socket":"s","session":"x","pane":"%0"}}""";
    private const string Screen = """{"t":"frame","seq":1,"rows":["$ claude","> "],"cursor":{"x":2,"y":1},"w":60,"h":2,"alt":0,"inMode":0,"dead":0,"back":0,"hist":0}""";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();
    private readonly FakeTerminalConnector _connector = new() { StaysOpen = true };
    private readonly BoardHubViewModel _hub;
    private readonly Channel<TerminalGrid?> _drawn = Channel.CreateUnbounded<TerminalGrid?>();

    public BoardHubLastPictureTests()
    {
        _server.SeedBoards(BoardSamples.Board([Card("crd_a", "claude-code/a"), Card("crd_b", "claude-code/b")], [], leftBehind: 0, BoardSamples.Github));
        _hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), _connector, new FakeTimeProvider(BoardSamples.Noon))
        {
            DrawDetailFrame = Draw,
            DrawPeekFrame = Draw,
        };
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _hub.Dispose();

    private void Draw(TerminalGrid? grid) => _ = _drawn.Writer.TryWrite(grid);

    private static BoardCardView Card(string id, string session) => BoardSamples.Card(id, "In Progress", id, sessions: 1) with { Sessions = [session] };

    private BoardCardViewModel Shown(string id) => _hub.Columns.SelectMany(static c => c.Cards).Single(c => string.Equals(c.Id, id, StringComparison.Ordinal));

    // The next picture drawn, waiting for a live one.
    private async Task<TerminalGrid?> Next() => await _drawn.Reader.ReadAsync(Token).AsTask().WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, Token);

    // What opening the card drew before it returned: one picture (null clears the pane), or nothing.
    private (bool Drew, TerminalGrid? Grid) DrawnAtOnce(Action open)
    {
        open();
        return (_drawn.Reader.TryRead(out var grid), grid);
    }

    // Opens the first card and waits for its live frame; no later socket sends one.
    private async Task<TerminalGrid> SeeLive(Action<BoardCardViewModel> open)
    {
        await _hub.Refresh(_url, Token);
        _connector.Script = [Ready, Screen];
        open(Shown("crd_a"));
        TerminalGrid? live = null;
        while (live is null)
        {
            live = await Next();
        }

        _connector.Script = [Ready];
        return live;
    }

    [Fact]
    public async Task A_retry_in_the_peek_asks_the_server_when_the_card_no_longer_lists_the_session()
    {
        (_connector.StaysOpen, _connector.Script, _connector.EndsWith) = (false, [], 4017);
        await _hub.Refresh(_url, Token);
        _hub.OpenPeek(Shown("crd_a"));
        for (var i = 0; i < 200 && _hub.PeekTerminal.State != TerminalState.CantTell; i++)
        {
            await Task.Delay(10, Token);
        }

        _server.SeedBoards(BoardSamples.Board([BoardSamples.Card("crd_a", "In Progress", "crd_a", sessions: 1) with { Sessions = [] }], [], leftBehind: 0, BoardSamples.Github));
        await _hub.Refresh(_url, Token);
        _hub.PeekTerminal.RetryNow();

        Assert.Equal(["claude-code/a", "claude-code/a"], _connector.Connected);
    }

    [Fact]
    public async Task A_card_opened_again_shows_its_own_last_picture_dimmed_at_once()
    {
        var live = await SeeLive(_hub.SelectCard);

        var other = DrawnAtOnce(() => _hub.SelectCard(Shown("crd_b")));
        var (_, grid) = DrawnAtOnce(() => _hub.SelectCard(Shown("crd_a")));

        Assert.Equal((true, null), other);
        Assert.Same(live, grid);
        Assert.True(_hub.DetailTerminal.IsDimmed);
    }

    [Fact]
    public async Task Peek_shows_the_sessions_last_picture_or_an_empty_pane()
    {
        var live = await SeeLive(_hub.OpenPeek);

        var other = DrawnAtOnce(() => _hub.OpenPeek(Shown("crd_b")));
        var (_, grid) = DrawnAtOnce(() => _hub.OpenPeek(Shown("crd_a")));

        Assert.Equal((true, null), other);
        Assert.Same(live, grid);
        Assert.True(_hub.PeekTerminal.IsDimmed);
    }

    [Fact]
    public async Task The_live_frame_takes_the_last_pictures_place()
    {
        var last = await SeeLive(_hub.SelectCard);
        _hub.CloseDetail();
        _connector.Script = [Ready, Screen];

        _hub.SelectCard(Shown("crd_a"));
        var replayed = await Next();
        var live = await Next();

        Assert.Same(last, replayed);
        Assert.NotNull(live);
        Assert.NotSame(last, live);
        Assert.False(_hub.DetailTerminal.IsDimmed);
    }
}

using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Once GitHub is connected and the board's repo isn't read, the board offers to read it in place of "Connect GitHub for PR Radar"; one press adds it and the board says that it reads.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardReadPullsTests
{
    private const string Reading = "Reading pull requests of acme/app. The first read can take a few minutes.";
    private static readonly Uri _url = new("http://127.0.0.1:7410/");
    private static readonly ComposedBoardView _unread = Board(github: null) with { ReadPulls = "acme/app" };
    private readonly FakeSindriApi _server = new();
    private int _connects;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ComposedBoardView Board(BoardSourceView? github) => BoardSamples.Board([], [], leftBehind: 0, github);

    private async Task<BoardHubViewModel> Shown(ComposedBoardView board)
    {
        _server.SeedBoards(board);
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()));
        hub.ConnectRequested += (_, _) => _connects++;
        await hub.Refresh(_url, Token);
        return hub;
    }

    private async Task Serve(BoardHubViewModel hub, ComposedBoardView board)
    {
        _server.SeedBoards(board);
        await hub.Refresh(_url, Token);
    }

    [Fact]
    public async Task The_board_offers_its_repo_and_one_press_reads_it()
    {
        var hub = await Shown(_unread);
        Assert.Equal((true, "Read pull requests of acme/app", string.Empty), (hub.ShowsConnect, hub.ConnectText, hub.SourceText));

        _server.SeedBoards(Board(new BoardSourceView("github", Usable: false, LastSync: null)));
        await hub.PressConnect(Token);

        Assert.Equal(["acme/app"], _server.ReadPullsRepos, StringComparer.Ordinal);
        Assert.Equal((false, Reading, 0), (hub.ShowsConnect, hub.SourceText, _connects));
    }

    [Fact]
    public async Task The_reading_line_ends_when_GitHub_was_read()
    {
        var hub = await Shown(_unread with { Github = BoardSamples.Github });   // another repo is read already
        _server.SeedBoards(Board(BoardSamples.Github));
        await hub.PressConnect(Token);
        var reading = hub.SourceText;

        await Serve(hub, Board(BoardSamples.Github with { LastSync = BoardSamples.Noon.AddMinutes(5) }));   // the same cards: only the last sync differs

        Assert.Equal((Reading, string.Empty, false), (reading, hub.SourceText, hub.ShowsConnect));
    }

    [Fact]
    public async Task The_reading_line_gives_way_to_why_GitHub_cant_be_read()
    {
        var hub = await Shown(_unread);
        await hub.PressConnect(Token);

        await Serve(hub, Board(new BoardSourceView("github", Usable: false, LastSync: null, "SND-INDEX-401")));

        Assert.Equal((true, "Connect GitHub for PR Radar", "GitHub isn't syncing (SND-INDEX-401). The radar may be out of date."), (hub.ShowsConnect, hub.ConnectText, hub.SourceText));
    }

    [Fact]
    public async Task A_refused_press_keeps_the_offer_and_says_why()
    {
        var hub = await Shown(_unread);
        _server.ReadPullsAnswer = RouteAnswer.Problem("reviews-repos", "not-in-profile");

        await hub.PressConnect(Token);

        Assert.Equal((true, "Read pull requests of acme/app"), (hub.ShowsConnect, hub.ConnectText));
        Assert.StartsWith("Couldn't add acme/app. ", hub.SourceText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task With_no_repo_to_offer_a_press_opens_Connections()
    {
        var hub = await Shown(Board(github: null));

        await hub.PressConnect(Token);

        Assert.Equal((1, 0), (_connects, _server.ReadPullsRepos.Count));
    }
}

using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Services;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.ViewModels.Wall;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Wall;

/// <summary>What the Wall says with no pane: with sessions running elsewhere it names them and the way onto the board (issue 6531).</summary>
[Lane(TestLane.Unit)]
public sealed class LiveWallEmptyStateTests : IDisposable
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");
    private readonly InlineUiContext _ui = new();
    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new();
    private readonly FakeTimeProvider _clock = new(A.Noon);
    private readonly InMemoryPreferencesStore _store = new();

    public void Dispose() => _ui.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private LiveWallViewModel NewWall() => new(_server, new WallLayoutStore(new Preferences(_store)), _clock, connector: null, () => "brd_1", isMac: true);

    [Fact]
    public void With_no_session_running_the_wall_says_to_start_one()
    {
        using var wall = NewWall();

        wall.SyncSessions([], _url, running: 0);

        Assert.Equal((Labels.WallEmptyTitle, Labels.WallEmptyText), (wall.EmptyTitle, wall.EmptyText));
    }

    [Theory]
    [InlineData(1, "1 agent session is running, but not on this board")]
    [InlineData(4, "4 agent sessions are running, but none on this board")]
    public void With_sessions_running_elsewhere_the_wall_says_how_many_and_how_to_get_a_pane(int running, string title)
    {
        using var wall = NewWall();

        wall.SyncSessions([], _url, running);

        Assert.Equal(title, wall.EmptyTitle);
        Assert.Contains("sindri session bind", wall.EmptyText, StringComparison.Ordinal);
        Assert.Contains("that Sindri started, or one in Rex", wall.EmptyText, StringComparison.Ordinal);   // no other session can bind
        Assert.Contains("--rex-block \"$REX_BLOCK\"", wall.EmptyText, StringComparison.Ordinal);
    }

    [Fact]
    public void The_wall_says_to_start_one_again_when_the_last_session_ends()
    {
        using var wall = NewWall();
        wall.SyncSessions([], _url, running: 4);

        wall.SyncSessions([], _url, running: 0);

        Assert.Equal((Labels.WallEmptyTitle, Labels.WallEmptyText), (wall.EmptyTitle, wall.EmptyText));
    }

    [Fact]
    public async Task The_shell_gives_the_wall_the_live_count_of_the_list_it_reads()
    {
        var body = JsonNode.Parse(SessionAnswers.List().Body)!; // why: the golden is a JSON document
        body["sessions"] = new JsonArray();
        body["counts"]!["live"] = 4;
        _server.SessionAnswer = new RouteAnswer(HttpStatusCode.OK, body.ToJsonString());
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, _clock, new Preferences(_store), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await Eventually(() => shell.State == ShellState.Normal);

        Assert.True(shell.OpenWall());

        await Eventually(() => shell.Wall.EmptyTitle.StartsWith("4 agent sessions", StringComparison.Ordinal));
    }

    // a list that was refused right after a restart may be followed by no event at all
    [Fact]
    public async Task The_shell_reads_the_walls_sessions_again_with_no_event()
    {
        var body = JsonNode.Parse(SessionAnswers.List().Body)!; // why: the golden is a JSON document
        body["sessions"] = new JsonArray();
        body["counts"]!["live"] = 4;
        _server.SessionAnswer = new RouteAnswer(HttpStatusCode.OK, body.ToJsonString());
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, _clock, new Preferences(_store), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await Eventually(() => shell.State == ShellState.Normal);
        Assert.True(shell.OpenWall());
        await Eventually(() => shell.Wall.EmptyTitle.StartsWith("4 agent sessions", StringComparison.Ordinal));
        body["counts"]!["live"] = 2;
        _server.SessionAnswer = new RouteAnswer(HttpStatusCode.OK, body.ToJsonString());

        await Eventually(() =>
        {
            _clock.Advance(HealthViewModel.PingEvery);
            return shell.Wall.EmptyTitle.StartsWith("2 agent sessions", StringComparison.Ordinal);
        });
    }

    private static async Task Eventually(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            await Task.Delay(5, Token);
        }

        Assert.True(condition());
    }
}

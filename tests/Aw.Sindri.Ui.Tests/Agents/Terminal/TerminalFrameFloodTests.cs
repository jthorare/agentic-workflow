using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.Tests.Agents.Terminal;

/// <summary>An agent that streams faster than the pane draws (#5742): the frames in between are dropped, the newest one is drawn, and a key doesn't wait behind them.</summary>
[Lane(TestLane.Unit)]
public sealed class TerminalFrameFloodTests
{
    private const int Frames = 50;
    private const string ReadyJson = "{\"t\":\"ready\",\"v\":1,\"host\":{\"socket\":\"s\",\"session\":\"x\",\"pane\":\"%0\"}}";
    private const string PingJson = "{\"t\":\"ping\"}";

    // Long enough for a busy computer to read the script; a session that reads on the drawing thread waits all of it.
    private static readonly TimeSpan _readLimit = TimeSpan.FromSeconds(3);

    private readonly List<string> _drawn = [];
    private readonly FakeTerminalConnector _socket = new();
    private readonly TerminalFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string Frame(int number) => string.Create(
        CultureInfo.InvariantCulture,
        $$"""{"t":"frame","seq":{{number}},"rows":["frame {{number}}"],"cursor":{"x":0,"y":0},"w":20,"h":1,"alt":0,"inMode":0,"dead":0,"back":0,"hist":0}""");

    // Plays ready, the flood and the tail. The first draw is slow: it ends only when the whole script was read, as on a UI thread that is busy meanwhile.
    private async Task Flood(Action<TerminalSession>? atFirstDraw = null, params string[] tail)
    {
        using var read = new SemaphoreSlim(0);
        _socket.Script = [ReadyJson, .. Enumerable.Range(1, Frames).Select(Frame), .. tail];
        var left = _socket.Script.Count;
        _socket.AfterMessage = taken =>
        {
            if (--left == 0)
            {
                _ = read.Release();
            }

            return Task.CompletedTask;
        };
        _f.View.Open(TerminalFixture.Lane(), TerminalOpenIntent.Look);
        TerminalSession? session = null;
        session = new TerminalSession(_socket, _f.View, grid =>
        {
            _drawn.Add(grid.RowText(0));
            if (_drawn.Count == 1)
            {
                atFirstDraw?.Invoke(session!);
                _ = read.Wait(_readLimit, Token);
            }
        });

        await session.Run(new TerminalOpen(new Uri("http://127.0.0.1:7410/"), "claude-code", "ideas", 20, 5), Token);
    }

    [Fact]
    public async Task Frames_that_arrive_during_a_draw_are_dropped_and_the_newest_is_drawn()
    {
        await Flood();

        Assert.InRange(_drawn.Count, 1, 2);
        Assert.Equal("frame 50", _drawn[^1]);
        Assert.Equal(["frame 50"], _f.View.Rows);
    }

    [Fact]
    public async Task A_key_typed_in_the_flood_goes_out_at_once_and_the_next_picture_is_the_newest()
    {
        var sentAtOnce = false;

        await Flood(session =>
        {
            var key = session.SendKey("A", "a", Token);
            sentAtOnce = key.IsCompletedSuccessfully && _socket.Sent.Contains(TerminalSocketMessages.Text("a"), StringComparer.Ordinal);
        });

        Assert.True(sentAtOnce);
        Assert.InRange(_drawn.Count, 1, 2);
        Assert.Equal("frame 50", _drawn[^1]);
    }

    [Fact]
    public async Task A_socket_that_dies_after_the_flood_still_shows_the_last_frame()
    {
        _socket.ThrowsAfterScript = true;

        await Flood();

        Assert.InRange(_drawn.Count, 1, 2);
        Assert.Equal(("frame 50", TerminalState.Reconnecting), (_drawn[^1], _f.View.State));
    }

    [Fact]
    public async Task A_ping_is_answered_while_the_pane_still_draws()
    {
        var answered = false;
        _socket.BeforeSend = json =>
        {
            answered |= _drawn.Count <= 1 && string.Equals(json, TerminalSocketMessages.Pong(), StringComparison.Ordinal);
            return Task.CompletedTask;
        };

        await Flood(atFirstDraw: null, PingJson);

        Assert.InRange(_drawn.Count, 1, 2);
        Assert.Contains(TerminalSocketMessages.Pong(), _socket.Sent, StringComparer.Ordinal);
        Assert.True(answered, "the pong waited for the draw");
    }
}

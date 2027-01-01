using System.Globalization;
using System.Text.Json;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>The Rex pane over Rex's control socket, against a fake server on a Unix socket (issue 5742), and the CLI when that connection is refused or breaks.</summary>
public sealed partial class RexTerminalPaneSourceTests
{
    [Fact]
    public async Task With_a_control_socket_the_pane_reads_and_types_without_starting_rex()
    {
        await using var rex = await Server();
        await using var pane = (await Rex().Open(Ref(), size: null, Token)).Value;
        using var limit = Limit();
        await using var frames = pane.Frames(limit.Token).GetAsyncEnumerator(limit.Token);
        Assert.Equal(["claude> "], (await Until(frames, static f => f.Seq == 1)).Rows);

        Assert.True((await pane.SendText("grüße", Token)).IsSuccess);
        _ = await Until(frames, static f => f.Rows[^1] == "claude> grüße");
        Assert.True((await pane.SendKey("C-u", Token)).IsSuccess);
        Assert.True((await pane.SendKey("PageUp", Token)).IsSuccess);
        Assert.True((await pane.Paste("a\nb", Token)).IsSuccess);

        Assert.Equal(["attach sess-9", "write grüße", "key_u ctrl press", "key_u ctrl release", "page_up  press", "page_up  release", "paste a\nb"], rex.Heard);
        Assert.Equal(["version", "block inspect blk_1 --json", "api call server.status"], Calls);
    }

    [Fact]
    public async Task Over_the_control_socket_the_first_look_for_an_echo_comes_3_ms_after_the_key()
    {
        await using var rex = await Server();
        var clock = new ArmedClock(ignored: TimeSpan.FromSeconds(3));   // the limit of each call on the socket
        await using var pane = (await Rex(clock).Open(Ref(), size: null, Token)).Value;
        using var limit = Limit();
        await using var frames = pane.Frames(limit.Token).GetAsyncEnumerator(limit.Token);
        Assert.True(await frames.MoveNextAsync());
        var next = frames.MoveNextAsync().AsTask();
        await clock.Armed(350, limit.Token);

        Assert.True((await pane.SendKey("Enter", Token)).IsSuccess);
        await clock.Armed(3, limit.Token);
        rex.Screen = "claude> echoed";
        clock.Advance(TimeSpan.FromMilliseconds(3));

        Assert.True(await next);
        Assert.Equal(["claude> echoed"], frames.Current.Rows);
    }

    [Fact]
    public async Task A_long_history_is_read_from_its_newest_part_and_a_scrolled_view_stays_on_its_lines()
    {
        await using var rex = await Server();
        rex.Screen = Lines(1, 90_000);   // over 1 MB
        await using var pane = (await Rex().Open(Ref(), new HostSize(100, 10), Token)).Value;
        using var limit = Limit();
        await using var frames = pane.Frames(limit.Token).GetAsyncEnumerator(limit.Token);
        var live = await Until(frames, static f => f.Seq == 1);
        Assert.Equal((10_000, "line 89991", "line 90000"), (live.Hist, live.Rows[0], live.Rows[^1]));
        Assert.True((await pane.Scroll(5, Token)).IsSuccess);
        _ = await Until(frames, static f => f.Back == 5);

        rex.Screen = Lines(1, 90_004);

        Assert.Equal("line 89986", (await Until(frames, static f => f.Back == 9)).Rows[0]);
    }

    [Theory]
    [InlineData("\u001b[?1049h\u001b[?1000h\u001b[?1006h", "wheel -1 4 6", 2)]   // the program takes the mouse: a notch for each three rows
    [InlineData("\u001b[?1049h", "arrow_up  press", 4)]                            // it does not: a key for each row
    public async Task On_the_alternate_screen_the_wheel_goes_to_the_program(string modes, string heard, int times)
    {
        await using var rex = await Server();
        rex.Screen = modes + Lines(1, 24);
        await using var pane = (await Rex().Open(Ref(), new HostSize(100, 20), Token)).Value;
        using var limit = Limit();
        await using var frames = pane.Frames(limit.Token).GetAsyncEnumerator(limit.Token);
        var frame = await Until(frames, static f => f.Seq == 1);
        Assert.Equal((true, 0, "line 5"), (frame.Alt, frame.Hist, frame.Rows[0]));

        Assert.True((await pane.Wheel(4, 5, 3, Token)).IsSuccess);

        Assert.Equal(times, rex.Heard.Count(h => h == heard));
    }

    [Fact]
    public async Task When_the_connection_breaks_the_pane_goes_on_with_the_cli()
    {
        await using var rex = await Server();
        await using var pane = (await Rex().Open(Ref(), size: null, Token)).Value;
        using var limit = Limit();
        await using var frames = pane.Frames(limit.Token).GetAsyncEnumerator(limit.Token);
        _ = await Until(frames, static f => f.Seq == 1);

        await rex.DisposeAsync();
        _ = await Until(frames, static f => f.Rows[0] == "claude> ready");   // what the CLI prints
        Assert.True((await pane.SendText("hi", Token)).IsSuccess);

        Assert.Equal("hi", await File.ReadAllTextAsync(Path.Combine(_bin, "typed"), Token));
    }

    [Theory]
    [InlineData("write", null)]   // the connection breaks
    [InlineData(null, "write")]   // Rex says nothing for 3 s
    public async Task Text_that_went_out_without_an_answer_is_never_typed_again(string? drops, string? ignores)
    {
        await using var rex = await Server();
        await using var pane = (await Rex().Open(Ref(), size: null, Token)).Value;
        (rex.Drops, rex.Ignores) = (drops, ignores);

        Assert.Equal("SND-AGENT-020", (await pane.SendText("rm x", Token)).Error.Code);

        Assert.DoesNotContain(Calls, static c => c.StartsWith("send", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_answer_without_a_payload_counts_as_typed()
    {
        await using var rex = await Server();
        await using var pane = (await Rex().Open(Ref(), size: null, Token)).Value;
        rex.AnswersBare = "write";

        Assert.True((await pane.SendText("hi", Token)).IsSuccess);

        Assert.DoesNotContain(Calls, static c => c.StartsWith("send", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_view_scrolled_to_the_top_keeps_its_lines_while_the_history_grows_long()
    {
        await using var rex = await Server();
        rex.Screen = "\u001b[?2004h" + Long(100);   // 100 kB
        await using var pane = (await Rex().Open(Ref(), new HostSize(100, 10), Token)).Value;
        using var limit = Limit();
        await using var frames = pane.Frames(limit.Token).GetAsyncEnumerator(limit.Token);
        _ = await Until(frames, static f => f.Seq == 1);
        Assert.True((await pane.Scroll(90, Token)).IsSuccess);
        var top = (await Until(frames, static f => f.Back == 90)).Rows;

        foreach (var rows in (int[])[700, 1_500])   // 0.7 MB, then 1.5 MB: past what is read of a live view
        {
            rex.Screen = "\u001b[?2004h" + Long(rows);

            Assert.Equal(top, (await Until(frames, f => f.Hist == rows - 10)).Rows, StringComparer.Ordinal);
        }
    }

    [Fact]
    public async Task A_long_history_of_wide_characters_is_read_whole_across_its_parts()
    {
        await using var rex = await Server();
        rex.Screen = string.Concat(Enumerable.Range(1, 9_000).Select(static i => Wide(i) + "\n"));   // about 1.3 MB
        await using var pane = (await Rex().Open(Ref(), new HostSize(100, 10), Token)).Value;
        using var limit = Limit();
        await using var frames = pane.Frames(limit.Token).GetAsyncEnumerator(limit.Token);
        var live = await Until(frames, static f => f.Seq == 1);

        for (var back = 10; back < live.Hist; back += 10)
        {
            Assert.True((await pane.Scroll(back, Token)).IsSuccess);
            var rows = (await Until(frames, f => f.Back == back)).Rows;
            Assert.Equal(Enumerable.Range(9_000 - back - 9, 10).Select(Wide), rows, StringComparer.Ordinal);
        }
    }

    [Fact]
    public async Task A_call_that_the_socket_refuses_is_made_with_the_cli()
    {
        await using var rex = await Server();
        await using var pane = (await Rex().Open(Ref(), size: null, Token)).Value;
        rex.Refuses = "write";

        Assert.True((await pane.SendText("hi", Token)).IsSuccess);

        Assert.Equal("hi", await File.ReadAllTextAsync(Path.Combine(_bin, "typed"), Token));
    }

    [Theory]
    [InlineData("rex.control.v2", null)]
    [InlineData("rex.control.v1", "session.attach")]
    public async Task A_rex_that_speaks_otherwise_is_used_through_the_cli(string protocol, string? refuses)
    {
        await using var rex = await Server();
        (rex.Protocol, rex.Refuses) = (protocol, refuses);

        await using var pane = (await Rex().Open(Ref(), size: null, Token)).Value;

        Assert.Equal(["claude> ready", "line two"], (await First(pane)).Rows);
    }

    private static string Long(int rows) =>
        string.Concat(Enumerable.Range(1, rows).Select(static i => i.ToString(CultureInfo.InvariantCulture) + new string('x', 1_000) + "\n"));

    private static string Wide(int row) => row.ToString(CultureInfo.InvariantCulture) + " ééééééééééééééééééééééééééééééééé€€€€€€€€€€€€€€€€€€€€€€€";

    private async Task<FakeRexServer> Server()
    {
        var server = await FakeRexServer.Start(Path.Combine(_bin, "s"), Token);
        await File.WriteAllTextAsync(Path.Combine(_bin, "status.json"), JsonSerializer.Serialize(new { listeners = new[] { new { transport = "unix", addresses = new[] { Path.Combine(_bin, "s") } } } }), Token);
        return server;
    }
}

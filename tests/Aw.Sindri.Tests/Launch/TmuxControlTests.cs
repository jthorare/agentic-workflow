using System.Text;
using System.IO.Pipelines;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

[Lane(TestLane.Unit)]
public sealed class TmuxControlTests
{
    private static List<TmuxControlEvent> Read(params string[] lines)
    {
        var parser = new TmuxControlParser();
        return [.. lines.Select(l => parser.Feed(Encoding.UTF8.GetBytes(l))).OfType<TmuxControlEvent>()];
    }

    [Fact]
    public void A_reply_ends_only_at_the_line_with_its_own_time_and_number()
    {
        var reply = Assert.IsType<TmuxControlEvent.Reply>(Assert.Single(Read("%begin 10 7 1", "%end 10 6 1", "%exit", "%output %0 x", "%end 10 7 1")));

        Assert.True(reply.Ok);
        Assert.True(reply.Ours);
        Assert.Equal(["%end 10 6 1", "%exit", "%output %0 x"], reply.Lines, StringComparer.Ordinal);
    }

    [Fact]
    public void An_error_reply_is_not_ok_and_the_attach_block_is_not_ours()
    {
        var events = Read("%begin 10 1 0", "%end 10 1 0", "%begin 11 2 1", "can't find pane: %99", "%error 11 2 1");

        Assert.Equal([(true, false), (false, true)], events.Cast<TmuxControlEvent.Reply>().Select(static r => (r.Ok, r.Ours)));
    }

    [Fact]
    public void Attach_output_pause_and_exit_name_what_they_are_about_and_keep_no_bytes()
    {
        var events = Read("%session-changed $0 s", "%output %3 abc", "%extended-output %4 0 : abc", "%pause %4", "%exit");

        Assert.Equal<TmuxControlEvent>([new TmuxControlEvent.Attached("$0"), new TmuxControlEvent.Output("%3"), new TmuxControlEvent.Output("%4"), new TmuxControlEvent.Paused("%4"), new TmuxControlEvent.Exited()], events);
    }

    private static string Line(IReadOnlyList<string> args) => TmuxControlLine.From(TmuxList.Foreign, args)!.Text;

    [Fact]
    public void Typed_text_reaches_the_command_line_only_as_hex()
    {
        var line = Line(Assert.Single(TmuxControlCommand.Type("%0", "é;#{\n'\"")));

        Assert.Equal("send-keys -t %0 -H c3 a9 3b 23 7b 0a 27 22", line);
    }

    [Fact]
    public void A_long_text_is_split_and_empty_text_makes_no_call()
    {
        Assert.Equal(3, TmuxControlCommand.Type("%0", new string('a', 600)).Count);
        Assert.Empty(TmuxControlCommand.Type("%0", string.Empty));
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("ls\n")]
    [InlineData("a\n\n\nb\n")]
    [InlineData("\r\n")]
    public void No_line_is_empty_or_holds_a_line_break_whatever_was_typed(string text)
    {
        var lines = TmuxControlCommand.Type("%0", text).Select(Line).ToList();

        Assert.NotEmpty(lines);
        Assert.All(lines, static line => Assert.StartsWith("send-keys -t %0 -H ", line, StringComparison.Ordinal));
        Assert.All(lines, static line => Assert.DoesNotContain('\n', line));
    }

    [Theory]
    [InlineData("kill-server")]
    [InlineData("send-keys", "-t", "%0\nkill-server", "Up")]
    [InlineData("send-keys", "-t", "%0", "-H", "0a;")]
    [InlineData("send-keys", "-t", "%0", "Up; kill-server")]
    [InlineData("refresh-client", "-A", "%0:off")]
    [InlineData("display-message", "-p", "-t", "%0", "a'\nkill-server")]
    public void A_call_the_allowlist_refuses_gets_no_line(params string[] args) => Assert.Null(TmuxControlLine.From(TmuxList.Foreign, args));

    [Fact]
    public void A_format_is_quoted_and_the_attach_call_keeps_the_window_size()
    {
        Assert.Equal("display-message -p -t %0 '#{cursor_x} #{pid}'", Line(["display-message", "-p", "-t", "%0", "#{cursor_x} #{pid}"]));
        Assert.Equal("-u -C attach-session -f ignore-size,pause-after=5 -t =snd-mate", Line(TmuxControlCommand.Attach("snd-mate")));
    }

    [Fact]
    public void A_reply_over_the_line_limit_is_not_ok()
    {
        var reply = Assert.IsType<TmuxControlEvent.Reply>(Assert.Single(Read(["%begin 1 1 1", .. Enumerable.Repeat("x", 4097), "%end 1 1 1"])));

        Assert.False(reply.Ok);
    }
}

[Lane(TestLane.Unit)]
public sealed class TmuxControlClientTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static TmuxControlLine Up => TmuxControlLine.From(TmuxList.Foreign, ["send-keys", "-t", "%0", "Up"])!;

    private static async Task<string> Sent(StreamReader reader) => await reader.ReadLineAsync(Token) ?? string.Empty;

    [Fact]
    public async Task Answers_match_calls_in_order_and_output_names_its_pane()
    {
        var down = new Pipe();
        var up = new Pipe();
        var panes = new List<string>();
        await using var client = new TmuxControlClient(down.Reader.AsStream(), up.Writer.AsStream(), static () => { }, panes.Add, TimeProvider.System);
        using var sent = new StreamReader(up.Reader.AsStream());

        var first = client.Run([Up, Up], Token);
        var second = client.Run([Up], Token);
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal("send-keys -t %0 Up", await Sent(sent));
        }

        await down.Writer.WriteAsync("%begin 1 1 0\n%end 1 1 0\n%output %2 x\n%begin 1 2 1\nA\n%end 1 2 1\n%begin 1 3 1\nB\n%end 1 3 1\n%begin 1 4 1\nC\n%end 1 4 1\n"u8.ToArray(), Token);

        Assert.Equal(["A", "B"], (await first).Replies.SelectMany(static r => r.Lines), StringComparer.Ordinal);
        Assert.Equal(["C"], (await second).Replies.SelectMany(static r => r.Lines), StringComparer.Ordinal);
        Assert.Equal(["%2"], panes, StringComparer.Ordinal);
    }

    [Fact]
    public async Task An_exit_leaves_a_written_call_unknown_and_a_later_one_not_sent()
    {
        var down = new Pipe();
        var up = new Pipe();
        var ended = 0;
        await using var client = new TmuxControlClient(down.Reader.AsStream(), up.Writer.AsStream(), () => ended++, static _ => { }, TimeProvider.System);

        var waiting = client.Run([Up], Token);
        await down.Writer.WriteAsync("%exit\n"u8.ToArray(), Token);

        Assert.Equal(TmuxControlState.Unknown, (await waiting).State);
        Assert.Equal(TmuxControlState.NotSent, (await client.Run([Up], Token)).State);
        Assert.Equal(1, ended);
    }

    [Fact]
    public async Task A_tmux_that_stops_reading_is_timed_out_and_its_process_ended()
    {
        var time = new FakeTimeProvider();
        var down = new Pipe();
        var full = new Pipe(new PipeOptions(pauseWriterThreshold: 1, resumeWriterThreshold: 1));
        var ended = false;
        await using var client = new TmuxControlClient(down.Reader.AsStream(), full.Writer.AsStream(), () => ended = true, static _ => { }, time);

        var stuck = client.Run([Up], Token);
        time.Advance(TimeSpan.FromSeconds(6));

        Assert.Equal(TmuxControlState.Unknown, (await stuck).State);
        Assert.True(ended);
    }

    [Fact]
    public async Task Two_viewers_typing_at_once_never_mix_their_lines_on_a_pane()
    {
        var down = new Pipe();
        var up = new Pipe(new PipeOptions(pauseWriterThreshold: 1, resumeWriterThreshold: 1));   // the first write waits, so the second call arrives meanwhile
        await using var client = new TmuxControlClient(down.Reader.AsStream(), up.Writer.AsStream(), static () => { }, static _ => { }, TimeProvider.System);
        using var sent = new StreamReader(up.Reader.AsStream());
        var down2 = TmuxControlLine.From(TmuxList.Foreign, ["send-keys", "-t", "%0", "Down"])!;

        var first = client.Run([Up, Up], Token);
        var second = client.Run([down2, down2], Token);
        string[] lines = [await Sent(sent), await Sent(sent), await Sent(sent), await Sent(sent)];
        await down.Writer.WriteAsync("%begin 1 1 1\n%end 1 1 1\n%begin 1 2 1\n%end 1 2 1\n%begin 1 3 1\n%end 1 3 1\n%begin 1 4 1\n%end 1 4 1\n"u8.ToArray(), Token);

        Assert.Equal(["send-keys -t %0 Up", "send-keys -t %0 Up", "send-keys -t %0 Down", "send-keys -t %0 Down"], lines, StringComparer.Ordinal);
        Assert.True((await first).Ok);
        Assert.True((await second).Ok);
    }

    [Fact]
    public async Task A_viewer_that_leaves_mid_call_leaves_the_shared_client_to_the_others()
    {
        var down = new Pipe();
        var up = new Pipe();
        await using var client = new TmuxControlClient(down.Reader.AsStream(), up.Writer.AsStream(), static () => { }, static _ => { }, TimeProvider.System);
        using var sent = new StreamReader(up.Reader.AsStream());
        using var leaving = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var left = client.Run([Up], leaving.Token);
        _ = await Sent(sent);
        await leaving.CancelAsync();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => left);
        var stayed = client.Run([Up], Token);
        _ = await Sent(sent);
        await down.Writer.WriteAsync("%begin 1 1 1\nfirst\n%end 1 1 1\n%begin 1 2 1\nsecond\n%end 1 2 1\n"u8.ToArray(), Token);

        Assert.Equal(["second"], (await stayed).Replies.SelectMany(static r => r.Lines), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Disposing_the_client_ends_its_process_once()
    {
        var ended = 0;
        var client = new TmuxControlClient(new Pipe().Reader.AsStream(), new Pipe().Writer.AsStream(), () => ended++, static _ => { }, TimeProvider.System);

        await client.DisposeAsync();

        Assert.Equal(1, ended);
    }
}

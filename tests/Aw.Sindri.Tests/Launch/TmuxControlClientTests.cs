using System.IO.Pipelines;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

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

        _ = await down.Writer.WriteAsync("%begin 1 1 0\n%end 1 1 0\n%output %2 x\n%begin 1 2 1\nA\n%end 1 2 1\n%begin 1 3 1\nB\n%end 1 3 1\n%begin 1 4 1\nC\n%end 1 4 1\n"u8.ToArray(), Token);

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
        _ = await down.Writer.WriteAsync("%exit\n"u8.ToArray(), Token);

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
        _ = await down.Writer.WriteAsync("%begin 1 1 1\n%end 1 1 1\n%begin 1 2 1\n%end 1 2 1\n%begin 1 3 1\n%end 1 3 1\n%begin 1 4 1\n%end 1 4 1\n"u8.ToArray(), Token);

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
        _ = await down.Writer.WriteAsync("%begin 1 1 1\nfirst\n%end 1 1 1\n%begin 1 2 1\nsecond\n%end 1 2 1\n"u8.ToArray(), Token);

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

using System.IO.Pipelines;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>A tmux that answers no key in time keeps the client for a bounded time, so what is typed next goes behind it in the same pipe.</summary>
[Lane(TestLane.Unit)]
public sealed class TmuxControlClientStallTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly Pipe _down = new();
    private readonly Pipe _up = new();
    private int _ended;

    private TaskCompletionSource Ended { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static TmuxControlLine Key(string name) => TmuxControlLine.From(TmuxList.Foreign, ["send-keys", "-t", "%0", name])!;

    private static TmuxControlLine Read => TmuxControlLine.From(TmuxList.Foreign, ["display-message", "-p", "-t", "%0", "x"])!;

    [Fact]
    public async Task A_key_behind_an_unanswered_one_is_written_at_once_and_a_read_does_not_wait()
    {
        await using var client = Client();
        using var sent = new StreamReader(_up.Reader.AsStream());
        await RunOut(client, Key("Up"));

        var key = await Soon(client.Run([Key("Down")], Token));
        var read = await Soon(client.Run([Read], Token));

        Assert.Equal(TmuxControlState.Unknown, key.State);
        Assert.Equal(TmuxControlState.NotSent, read.State);
        Assert.Equal("send-keys -t %0 Up", await sent.ReadLineAsync(Token));
        Assert.Equal("send-keys -t %0 Down", await sent.ReadLineAsync(Token));
        Assert.Equal(0, _ended);
    }

    [Fact]
    public async Task The_answers_coming_end_the_stall_and_the_client_is_used_again()
    {
        await using var client = Client();
        await RunOut(client, Key("Up"));
        _ = await _down.Writer.WriteAsync("%begin 1 1 1\n%end 1 1 1\n%output %0 x\n"u8.ToArray(), Token);
        await Seen.Task.WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, Token);

        var read = client.Run([Read], Token);
        _ = await _down.Writer.WriteAsync("%begin 1 2 1\nA\n%end 1 2 1\n"u8.ToArray(), Token);
        var answer = await Soon(read);
        _time.Advance(TimeSpan.FromMinutes(5));

        Assert.Equal(["A"], answer.Replies.SelectMany(static r => r.Lines), StringComparer.Ordinal);
        Assert.False(client.Closed);
    }

    [Fact]
    public async Task A_tmux_that_stays_silent_past_the_bound_ends_the_client()
    {
        await using var client = Client();
        await RunOut(client, Read);
        Assert.False(client.Closed);

        _time.Advance(TimeSpan.FromSeconds(31));

        Assert.True(client.Closed);
        await Ended.Task.WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, Token);
    }

    private TaskCompletionSource Seen { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private TmuxControlClient Client() => new(_down.Reader.AsStream(), _up.Writer.AsStream(), End, _ => Seen.TrySetResult(), _time);

    private void End()
    {
        _ended++;
        _ = Ended.TrySetResult();
    }

    private async Task RunOut(TmuxControlClient client, TmuxControlLine line)
    {
        var call = client.Run([line], Token);
        _time.Advance(TimeSpan.FromSeconds(6));
        Assert.Equal(TmuxControlState.Unknown, (await Soon(call)).State);
    }

    private static Task<TmuxControlAnswer> Soon(Task<TmuxControlAnswer> call) => call.WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, Token);
}

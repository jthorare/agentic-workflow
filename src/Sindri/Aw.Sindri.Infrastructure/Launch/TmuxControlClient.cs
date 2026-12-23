using System.Collections.Concurrent;
using System.Text;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>What became of a call: <see cref="NotSent"/> may be made again another way, <see cref="Unknown"/> never, because tmux may have run it.</summary>
internal enum TmuxControlState
{
    Answered,
    NotSent,
    Unknown,
}

/// <summary>The answers to the lines of one call, in order, when <paramref name="State"/> is answered.</summary>
internal sealed record TmuxControlAnswer(TmuxControlState State, IReadOnlyList<TmuxControlEvent.Reply> Replies)
{
    public bool Ok => State == TmuxControlState.Answered && Replies.All(static r => r.Ok);
}

/// <summary>
/// One control client over the pipes of 'tmux -C attach-session'. Commands go out in order and tmux answers in the same order. A call that is not
/// written and answered in time closes the client, which ends the process: nothing is sent a second time.
/// </summary>
internal sealed class TmuxControlClient : IAsyncDisposable
{
    private static readonly TimeSpan _budget = TimeSpan.FromSeconds(5);
    private readonly Stream _from;
    private readonly Stream _to;
    private readonly Action _end;
    private readonly Action<string> _output;
    private readonly TimeProvider _time;
    private readonly ConcurrentQueue<TaskCompletionSource<TmuxControlEvent.Reply?>> _waiting = new();
    private readonly SemaphoreSlim _write = new(1, 1);
    private readonly CancellationTokenSource _closed = new();
    private readonly Task _reading;
    private int _ended;

    /// <param name="fromTmux">The client's stdout.</param>
    /// <param name="toTmux">The client's stdin.</param>
    /// <param name="end">Ends the process; called once.</param>
    /// <param name="output">Told the id of a pane that wrote something.</param>
    /// <param name="time">Times a call out.</param>
    public TmuxControlClient(Stream fromTmux, Stream toTmux, Action end, Action<string> output, TimeProvider time)
    {
        (_from, _to, _end, _output, _time) = (fromTmux, toTmux, end, output, time);
        _reading = Read();
    }

    /// <summary>Gets a value indicating whether the client is gone; a gone client sends nothing.</summary>
    public bool Closed => Volatile.Read(ref _ended) != 0;

    /// <summary>Sends the lines of one call with nothing between them, and waits for their answers.</summary>
    /// <param name="lines">At least one line.</param>
    /// <param name="cancellationToken">Cancels the call; lines already written leave it unknown.</param>
    /// <returns>The answer.</returns>
    public async Task<TmuxControlAnswer> Run(IReadOnlyList<TmuxControlLine> lines, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfZero(lines.Count);
        using var deadline = new CancellationTokenSource(_budget, _time);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, cancellationToken);
        var answers = new List<Task<TmuxControlEvent.Reply?>>(lines.Count);
        try
        {
            if (!await Write(lines, answers, either.Token).ConfigureAwait(false))
            {
                return new(TmuxControlState.NotSent, []);
            }

            var replies = await Task.WhenAll(answers).WaitAsync(either.Token).ConfigureAwait(false);
            return replies.Any(static r => r is null) ? new(TmuxControlState.Unknown, []) : new(TmuxControlState.Answered, replies!);
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException)
        {
            if (answers.Count == 0)   // nothing was written: the client is as it was
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Close().ConfigureAwait(false);   // the gate stayed busy for the whole budget
                return new(TmuxControlState.NotSent, []);
            }

            await Close().ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return new(TmuxControlState.Unknown, []);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Close().ConfigureAwait(false);
        await _reading.ConfigureAwait(false);
        _write.Dispose();
        _closed.Dispose();
    }

    private async Task<bool> Write(IReadOnlyList<TmuxControlLine> lines, List<Task<TmuxControlEvent.Reply?>> answers, CancellationToken cancellationToken)
    {
        await _write.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Closed)
            {
                return false;
            }

            foreach (var _ in lines)
            {
                var answer = new TaskCompletionSource<TmuxControlEvent.Reply?>(TaskCreationOptions.RunContinuationsAsynchronously);
                _waiting.Enqueue(answer);
                answers.Add(answer.Task);
            }

            if (Closed)   // closed between the check and the queueing: nobody else would answer these
            {
                Drain();
                return false;
            }

            var bytes = Encoding.UTF8.GetBytes(string.Concat(lines.Select(static l => l.Text + "\n")));
            await _to.WriteAsync(bytes, cancellationToken).AsTask().WaitAsync(cancellationToken).ConfigureAwait(false);
            await _to.FlushAsync(cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        finally
        {
            _ = _write.Release();
        }
    }

    private async Task Close()
    {
        if (Interlocked.Exchange(ref _ended, 1) == 0)
        {
            await _closed.CancelAsync().ConfigureAwait(false);
            _end();   // a tmux that stopped reading must not keep us attached, or a write blocked
        }

        Drain();
    }

    private void Drain()
    {
        while (_waiting.TryDequeue(out var waiting))
        {
            _ = waiting.TrySetResult(null);
        }
    }

    private async Task Read()
    {
        var parser = new TmuxControlParser();
        var line = new MemoryStream();
        var buffer = new byte[16 * 1024];
        try
        {
            int count;
            while ((count = await _from.ReadAsync(buffer, _closed.Token).ConfigureAwait(false)) > 0)
            {
                foreach (var b in buffer.AsSpan(0, count).ToArray())
                {
                    if (b != (byte)'\n')
                    {
                        line.WriteByte(b);
                        continue;
                    }

                    await Take(parser.Feed(line.GetBuffer().AsSpan(0, (int)line.Length))).ConfigureAwait(false);
                    line.SetLength(0);
                }
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // the pipe ended or the client was closed
        }

        await line.DisposeAsync().ConfigureAwait(false);
        await Close().ConfigureAwait(false);
    }

    private async Task Take(TmuxControlEvent? happened)
    {
        switch (happened)
        {
            case TmuxControlEvent.Reply { Ours: true } reply when _waiting.TryDequeue(out var waiting):
                _ = waiting.TrySetResult(reply);
                break;
            case TmuxControlEvent.Output output:
                _output(output.Pane);
                break;
            case TmuxControlEvent.Paused paused:
                // not awaited: its answer is read by this very loop
                _ = Resume(paused.Pane);
                _output(paused.Pane);
                break;
            case TmuxControlEvent.Exited:
                await Close().ConfigureAwait(false);
                break;
        }
    }

    private async Task Resume(string pane)
    {
        if (TmuxControlLine.From(TmuxList.Foreign, TmuxControlCommand.Continue(pane)) is { } line)
        {
            _ = await Run([line], CancellationToken.None).ConfigureAwait(false);
        }
    }
}

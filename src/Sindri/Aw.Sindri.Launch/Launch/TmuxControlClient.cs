using System.Collections.Concurrent;
using System.Text;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// One control client over the pipes of 'tmux -C attach-session'. Commands go out in order and tmux answers in the same order, and nothing is sent a
/// second time. A call that is not written in time closes the client, which ends the process; one that is written and not answered stalls it.
/// </summary>
internal sealed partial class TmuxControlClient : IAsyncDisposable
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
    private readonly TaskCompletionSource<bool> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private string? _session;
    private int _ended;

    /// <param name="fromTmux">The client's stdout.</param>
    /// <param name="toTmux">The client's stdin.</param>
    /// <param name="end">Ends the process; called once.</param>
    /// <param name="output">Told the id of a pane that wrote something.</param>
    /// <param name="time">Times a call out.</param>
    public TmuxControlClient(Stream fromTmux, Stream toTmux, Action end, Action<string> output, TimeProvider time)
    {
        (_from, _to, _end, _output, _time) = (fromTmux, toTmux, end, output, time);
        Ended = Read();
    }

    /// <summary>Gets a value indicating whether the client is gone; a gone client sends nothing.</summary>
    public bool Closed => Volatile.Read(ref _ended) != 0;

    /// <summary>Gets whether tmux took the attach; false when the client ended before it did. A line written before that would be of unknown fate.</summary>
    public Task<bool> Ready => _ready.Task;

    /// <summary>Gets the end of the reading: it completes once the client is gone.</summary>
    public Task Ended { get; }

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
        var written = false;
        try
        {
            var behind = Stalled;
            if ((behind && lines.All(Reads)) || !await Write(lines, answers, either.Token, deadline.Token).ConfigureAwait(false))
            {
                return new(TmuxControlState.NotSent, []);
            }

            written = true;

            // behind what tmux has not answered, a key is in the pipe and there is nothing to wait for
            return behind ? new(TmuxControlState.Unknown, []) : Answer(await Task.WhenAll(answers).WaitAsync(either.Token).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested && !deadline.IsCancellationRequested)
        {
            throw;   // one viewer left: the others share this client, and the answers to the lines it wrote are still taken in order
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException)
        {
            if (answers.Count == 0)   // nothing was written: the client is as it was
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Close().ConfigureAwait(false);   // the gate stayed busy for the whole budget
                return new(TmuxControlState.NotSent, []);
            }

            await GiveUp(stall: written && e is OperationCanceledException).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return new(TmuxControlState.Unknown, []);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Close().ConfigureAwait(false);
        await Ended.ConfigureAwait(false);
        _write.Dispose();
        _closed.Dispose();
    }

    private async Task<bool> Write(IReadOnlyList<TmuxControlLine> lines, List<Task<TmuxControlEvent.Reply?>> answers, CancellationToken waiting, CancellationToken cancellationToken)
    {
        await _write.WaitAsync(waiting).ConfigureAwait(false);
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

        _ = _ready.TrySetResult(false);
        Drain();
        Recover();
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
                Recover();
                break;
            case TmuxControlEvent.Output output:
                _output(output.Pane);
                break;
            case TmuxControlEvent.Paused paused:
                // not awaited: its answer is read by this very loop
                _ = Resume(paused.Pane);
                _output(paused.Pane);
                break;
            case TmuxControlEvent.Attached attached when _session is null:
                _session = attached.Session;
                _ = _ready.TrySetResult(true);
                break;
            case TmuxControlEvent.Attached attached when !string.Equals(attached.Session, _session, StringComparison.Ordinal):
            case TmuxControlEvent.Exited:   // or the session ended and tmux moved the client to another one
                await Close().ConfigureAwait(false);
                break;
            default:   // a line that completes nothing, or tmux's own reply to the attach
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

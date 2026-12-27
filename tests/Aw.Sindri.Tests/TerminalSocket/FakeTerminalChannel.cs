using System.Threading.Channels;
using Aw.Sindri.Features.TerminalSocket;

namespace Aw.Sindri.Tests.TerminalSocket;

/// <summary>A terminal channel fed with the client's messages; it records what the session sends and how it closes.</summary>
internal sealed class FakeTerminalChannel : ITerminalChannel
{
    private readonly Channel<string?> _incoming = Channel.CreateUnbounded<string?>();
    private readonly List<string> _sent = [];
    private int _received;
    private readonly Channel<bool> _sending = Channel.CreateBounded<bool>(1);   // one writer at a time

    public FakeTerminalChannel(params string[] messages)
    {
        foreach (var message in messages)
        {
            _ = _incoming.Writer.TryWrite(message);
        }
    }

    public IReadOnlyList<string> Sent
    {
        get
        {
            lock (_sent)
            {
                return [.. _sent];
            }
        }
    }

    /// <summary>Set by a test that withdraws the caller's access.</summary>
    public CancellationToken Cut { get; set; }

    /// <summary>A server that reads late: the receive after <c>Read</c> messages does not look before <c>Until</c> ends, and fails then on a token that was cancelled meanwhile, as a socket does.</summary>
    public (int Read, Task Until)? Late { get; set; }

    public bool PeerEnded { get; private set; }

    public (int Code, string Reason)? Closed { get; private set; }

    /// <summary>A peer that vanished: no send finishes until it is cancelled, and it holds the channel meanwhile, as the WebSocket channel does.</summary>
    public bool Stuck { get; set; }

    /// <summary>A peer that vanished just before the close: the close does not finish until it is cancelled.</summary>
    public bool CloseHangs { get; set; }

    /// <summary>The client answers the close a moment later, as a client does.</summary>
    public bool AnswersClose { get; set; }

    /// <summary>A receive was cancelled: on a real WebSocket that aborts the connection, and the peer can lose the close.</summary>
    public bool ReceiveCancelled { get; private set; }

    /// <summary>The client sends one more message.</summary>
    /// <param name="message">The message.</param>
    /// <returns>A completed task.</returns>
    public ValueTask Feed(string message) => _incoming.Writer.WriteAsync(message, TestContext.Current.CancellationToken);

    /// <summary>The client closes its side.</summary>
    public void End() => _incoming.Writer.TryComplete();

    public async Task WaitForSent(int count, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(30));   // a guard against a hang, not a race: a loaded unit lane is slow
        while (Sent.Count < count)
        {
            await Task.Delay(5, limit.Token);
        }
    }

    public async ValueTask<string?> Receive(CancellationToken cancellationToken)
    {
        try
        {
            if (Late is { } late && _received == late.Read)
            {
                await late.Until;
            }

            if (await _incoming.Reader.WaitToReadAsync(cancellationToken) && _incoming.Reader.TryRead(out var message))
            {
                _received++;
                return message;
            }

            PeerEnded = Closed is null;
            return null;
        }
        catch (OperationCanceledException)
        {
            ReceiveCancelled = true;
            throw;
        }
    }

    public async ValueTask Send(string json, CancellationToken cancellationToken)
    {
        await _sending.Writer.WriteAsync(item: true, cancellationToken);
        try
        {
            lock (_sent)
            {
                _sent.Add(json);
            }

            if (Stuck)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
        }
        finally
        {
            _ = _sending.Reader.TryRead(out _);
        }
    }

    public async ValueTask Close(int code, string reason, CancellationToken cancellationToken)
    {
        await _sending.Writer.WriteAsync(item: true, cancellationToken);
        try
        {
            if (CloseHangs)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }

            Closed = (code, reason);
            if (AnswersClose)
            {
                _ = Task.Delay(100, CancellationToken.None).ContinueWith(_ => End(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            }
        }
        finally
        {
            _ = _sending.Reader.TryRead(out _);
        }
    }
}

namespace Aw.Sindri.Features.TerminalSocket;

/// <summary>
/// Whether what a view typed may still reach the pane (issue 6669). Only the peer's own end (it closed, or its connection was lost) lets what
/// was heard still be typed, for a bounded time. Withdrawn access, Serve stopping and a close by Sindri drop it at once.
/// </summary>
internal sealed class TerminalTyping : IDisposable
{
    private static readonly TimeSpan _within = TimeSpan.FromSeconds(15);
    private readonly CancellationTokenSource _typing = new();
    private readonly ITerminalChannel _channel;
    private readonly CancellationToken _connection;
    private readonly CancellationTokenRegistration _cut;
    private readonly Action? _clientEnded;
    private int _bounded;

    public TerminalTyping(ITerminalChannel channel, CancellationToken connection, Action? clientEnded = null)
    {
        (_channel, _connection, _clientEnded) = (channel, connection, clientEnded);
        _cut = channel.Cut.Register(Drop);   // also when it comes after the peer's end
    }

    /// <summary>Gets the token every typing call runs under.</summary>
    public CancellationToken Token => _typing.Token;

    /// <summary>Nothing more is typed.</summary>
    public void Drop() => _typing.Cancel();

    /// <summary>The view ends. In doubt, this drops.</summary>
    public void End()
    {
        if (_channel.Cut.IsCancellationRequested || !(_channel.PeerEnded || _connection.IsCancellationRequested))
        {
            Drop();
        }
        else if (Interlocked.Exchange(ref _bounded, 1) == 0)
        {
            _typing.CancelAfter(_within);
            _clientEnded?.Invoke();
        }
    }

    public void Dispose()
    {
        _cut.Dispose();
        _typing.Dispose();
    }
}

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// A client whose tmux does not answer (<see cref="TmuxControlClient"/>, continued). Its pipe keeps the order and it stays on the server it attached to,
/// so for a bounded time what is typed next is written behind what waits, and a read is not sent at all. It ends when every answer has come or with the client.
/// </summary>
internal sealed partial class TmuxControlClient
{
    private static readonly TimeSpan _bound = TimeSpan.FromSeconds(30);
    private readonly Lock _stall = new();
    private ITimer? _stalled;

    /// <summary>Gets whether a written call ran out of its budget and not every answer has come since.</summary>
    public bool Stalled
    {
        get
        {
            lock (_stall)
            {
                return _stalled is not null;
            }
        }
    }

    private static TmuxControlAnswer Answer(TmuxControlEvent.Reply?[] replies)
    {
        IReadOnlyList<TmuxControlEvent.Reply> answered = [.. replies.OfType<TmuxControlEvent.Reply>()];
        return answered.Count == replies.Length ? new(TmuxControlState.Answered, answered) : new(TmuxControlState.Unknown, []);
    }

    // a call that was written whole may still be answered; one that was not leaves a pipe nothing more can go into
    private async Task GiveUp(bool stall)
    {
        if (stall)
        {
            Stall();
        }
        else
        {
            await Close().ConfigureAwait(false);
        }
    }

    private static bool Reads(TmuxControlLine line) =>
        line.Text.StartsWith("display-message ", StringComparison.Ordinal) || line.Text.StartsWith("capture-pane ", StringComparison.Ordinal);

    private void Stall()
    {
        lock (_stall)
        {
            if (_stalled is null && !Closed && !_waiting.IsEmpty)
            {
                _stalled = _time.CreateTimer(_ => _ = Close(), state: null, _bound, Timeout.InfiniteTimeSpan);
            }
        }
    }

    private void Recover()
    {
        lock (_stall)
        {
            if (Closed || _waiting.IsEmpty)
            {
                _stalled?.Dispose();
                _stalled = null;
            }
        }
    }
}

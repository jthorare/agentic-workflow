using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The reads that events ask for (<see cref="BoardHubViewModel"/>, continued; issue 5742): a burst reads at once and one more time, not once per round.</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>The shortest time between two board reads that events ask for.</summary>
    internal static readonly TimeSpan EventReadGap = TimeSpan.FromSeconds(1);

    private long? _eventReadAt;   // when an event's read was last asked for
    private CancellationTokenSource? _laterCts;   // there while an event's read waits for its turn
    private (string Board, long At)? _reading;   // the board read asked for last, until its answer is in

    // why: a busy Sindri sends events all the time, and a board drawn four times a second leaves no time for typing. A person's own write reads through Refresh, at once.
    private Task ReadForEvent(Uri url, CancellationToken cancellationToken)
    {
        if (_laterCts is { IsCancellationRequested: false })
        {
            return Task.CompletedTask;   // the read that waits is asked for after this event, so it holds it
        }

        var left = HasBoard && _eventReadAt is { } at ? EventReadGap - _clock.GetElapsedTime(at) : TimeSpan.Zero;
        if (left > TimeSpan.Zero)
        {
            _ = ReadLater(url, left, cancellationToken);
            return Task.CompletedTask;
        }

        _eventReadAt = _clock.GetTimestamp();
        return Read(url, cancellationToken);
    }

    private async Task ReadLater(Uri url, TimeSpan wait, CancellationToken cancellationToken)
    {
        var later = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _laterCts = later;
        try
        {
            await Task.Delay(wait, _clock, later.Token).ConfigureAwait(true);
            DropLater(later);   // an event from here on asks for a read of its own
            _eventReadAt = _clock.GetTimestamp();
            await Read(url, cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            DropLater(later);   // the board was hidden, or the follow that asked ended
        }
    }

    private void DropLater(CancellationTokenSource? later)
    {
        if (later is not null && ReferenceEquals(_laterCts, later))
        {
            _laterCts = null;
            later.Cancel();
            later.Dispose();
        }
    }

    private async Task<Result<BoardsView>> ReadBoard(Uri url, string board, CancellationToken cancellationToken)
    {
        var read = (board, _clock.GetTimestamp());
        _reading = read;
        try
        {
            return Finished.Take == BoardFinishedViewModel.Shown
                ? await _api.GetBoard(url, board, cancellationToken).ConfigureAwait(true)
                : await _api.GetBoard(url, board, Finished.Take, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            if (_reading == read)
            {
                _reading = null;
            }
        }
    }

    // why: the session beat leaves the board to a read on its way; one that hangs longer than a beat holds it back no more
    private bool IsOnItsWay(string board) =>
        _reading is { } read && string.Equals(read.Board, board, StringComparison.Ordinal) && _clock.GetElapsedTime(read.At) < SessionReadEvery;
}

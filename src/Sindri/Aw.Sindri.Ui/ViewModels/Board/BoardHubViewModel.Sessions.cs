namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The re-read that keeps "Agent working" true (<see cref="BoardHubViewModel"/>, continued).</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>How often a shown board with a session on a card is read again.</summary>
    internal static readonly TimeSpan SessionReadEvery = TimeSpan.FromSeconds(5);

    private CancellationTokenSource? _sessionsCts;

    // why: a session going busy or idle is collector state, not a ledger event, so no event tells the app to read again (#5810).
    private void WatchSessions(bool start)
    {
        if (!start)
        {
            return;
        }

        StopWatchingSessions();
        _sessionsCts = new CancellationTokenSource();
        _ = WatchSessionsAsync(_sessionsCts.Token);
    }

    private void StopWatchingSessions()
    {
        _sessionsCts?.Cancel();
        _sessionsCts?.Dispose();
        _sessionsCts = null;
        DropLater(_laterCts);
    }

    private async Task WatchSessionsAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                await Task.Delay(SessionReadEvery, _clock, cancellationToken).ConfigureAwait(true);
                if (_url is { } url && _drawn is { } board && !IsOnItsWay(board) && _cards.Values.Any(static c => c.SessionCount > 0 || c.HasSeatWait))
                {
                    await ReadSessions(url, board, cancellationToken).ConfigureAwait(true);
                }

                if (HasWaitingReplies)
                {
                    await ReadWaiting(cancellationToken).ConfigureAwait(true);
                }
                else if (PressedLately)
                {
                    await ReadSeatAgain().ConfigureAwait(true);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // the board was hidden or closed
        }
    }

    // Only the board itself, and only a good answer for the board still drawn: a failed beat leaves the page to the event reads.
    private async Task ReadSessions(Uri url, string board, CancellationToken cancellationToken)
    {
        var asked = ++_asked;
        var one = await ReadBoard(url, board, cancellationToken).ConfigureAwait(true);
        if (asked > _answered && one.IsSuccess && one.Value.Board is { } composed && string.Equals(board, _board, StringComparison.Ordinal))
        {
            _answered = asked;   // an event's read asked for earlier holds older data
            _boardCache[composed.Board.Id] = composed;
            Show(composed);
            LoadQuestions(url);
            LoadLastMessage();
            FollowDecision();
        }
    }
}

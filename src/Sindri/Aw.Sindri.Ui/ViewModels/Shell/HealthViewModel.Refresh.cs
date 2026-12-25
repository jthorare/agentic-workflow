using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>Refresh beside a stale pill (<see cref="HealthViewModel"/>, continued; §4.1 Stale and "sending").</summary>
internal sealed partial class HealthViewModel
{
    /// <summary>The API's base URL while connected, else null (commands and the sheet read it at the click).</summary>
    /// <returns>The URL, or null.</returns>
    internal Uri? ApiUrl() => IsNotRunning ? null : _url;   // nothing calls a Sindri that isn't there: a page opened then reads on reconnect

    private TaskCompletionSource _look = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Ends the follower's wait for its next look.</summary>
    internal void LookNow() => _look.TrySetResult();

    /// <summary>The follower's wait between two looks: <see cref="RetryEvery"/>, or less when <see cref="LookNow"/> asks.</summary>
    /// <param name="cancellationToken">Stops following.</param>
    /// <returns>When it is time to look.</returns>
    internal async Task NextLook(CancellationToken cancellationToken)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var beat = Task.Delay(RetryEvery, clock, stop.Token);
        var ended = await Task.WhenAny(beat, _look.Task).ConfigureAwait(true);
        if (ended != beat)
        {
            _look = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        await stop.CancelAsync().ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
    }

    private bool _contextMapInitialized;
    private long _contextMapSeen;
    private Uri? _contextMapUrl;
    private int _contextMapConnection = -1;
    private int _connectionEpoch;
    private Func<bool>? _cardsShown;

    /// <summary>Bumped on disconnect or when a different control-plane process/epoch answers, so gated followers re-initialize on reconnect.</summary>
    internal int ConnectionEpoch => Volatile.Read(ref _connectionEpoch);

    // The Context map card's read of a round: once on connect, while System is shown, or after a context, map, code-index or profile event.
    private async Task RefreshContextMap(Uri url, CancellationToken cancellationToken)
    {
        var connection = ConnectionEpoch;
        if (!url.Equals(_contextMapUrl) || connection != _contextMapConnection)
        {
            _contextMapInitialized = false;
        }

        var heard = MapEvents;
        var moved = heard != _contextMapSeen;
        var shown = _cardsShown?.Invoke() == true;
        if (_contextMapInitialized && !moved && !shown)
        {
            return;
        }

        if (await InTurn(() => ContextMap.TryRefresh(url, cancellationToken), shown).ConfigureAwait(true))
        {
            _contextMapInitialized = true;
            _contextMapSeen = heard;
            _contextMapUrl = url;
            _contextMapConnection = connection;
        }
    }

    /// <summary>How many rounds of re-reads have ended; a test (or a view) waits on it to know a read, answered or refused, was handled.</summary>
    internal int ViewReads { get; private set; }

    // Bumped each time the follow decides a state (a status shown, Not running, Unreadable, a mismatch), so a Refresh
    // whose answer comes after one knows it is late; and the lease the follow checked with ping (pid, epoch).
    private int _decisions;
    private (int Pid, long Epoch) _followed;

    /// <summary>The follow checked a control plane's lease with ping: a Refresh's answer counts only from that process.</summary>
    /// <param name="pid">Its process id.</param>
    /// <param name="epoch">Its lease epoch.</param>
    internal void Follows(int pid, long epoch)
    {
        lock (_gate)
        {
            if (_followed != (pid, epoch))
            {
                _followed = (pid, epoch);
                _ = Interlocked.Increment(ref _connectionEpoch);
            }
        }
    }

    /// <summary>
    /// Refresh (§4.1 Stale): reads the status again, a query. While it is in flight Refresh takes no click (a second one
    /// does nothing), and after <see cref="SendingAfter"/> "Sending…" shows; both clear when the answer comes.
    /// </summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal async Task Refresh(CancellationToken cancellationToken)
    {
        if (_url is not { } url || !CanRefresh)
        {
            return;
        }

        CanRefresh = false;
        var attempt = ++_refreshes;
        var sending = clock.CreateTimer(_ => _ui.PostOrInline(() => IsSending = !CanRefresh && attempt == _refreshes), state: null, SendingAfter, Timeout.InfiniteTimeSpan);
        try
        {
            await using (sending.ConfigureAwait(true))
            {
                await Answer(url, cancellationToken).ConfigureAwait(true);
            }
        }
        finally
        {
            IsSending = false;
            CanRefresh = true;
        }
    }

    // The answer counts only if the follow decided nothing while it was in flight, the views are still Normal or Stale,
    // and it came from the process and epoch the follow checked with ping; otherwise it is dropped (review run 3,
    // julik-frontend-races-reviewer-1), so a late answer never shows Running over Not running or Unreadable.
    private async Task Answer(Uri url, CancellationToken cancellationToken)
    {
        var decided = Volatile.Read(ref _decisions);
        var status = await api.ReadStatus(url, cancellationToken).ConfigureAwait(true);
        lock (_gate)
        {
            if (decided != _decisions || State is not (ShellState.Normal or ShellState.Stale))
            {
                return;
            }

            if (status.IsError)
            {
                if (SindriApiReads.IsViewsBehind(status.Error))
                {
                    return;   // "views behind" is an answer from a live Sindri, not a failed refresh
                }

                _failedRefreshes++;
                Word();
                return;
            }

            if (status.Value.Pid != _followed.Pid || status.Value.Epoch != _followed.Epoch)
            {
                return;
            }
        }

        Show(url, status.Value);
    }
}

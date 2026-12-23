using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>Refresh beside a stale pill (<see cref="HealthViewModel"/>, continued; §4.1 Stale and "sending").</summary>
internal sealed partial class HealthViewModel
{
    private readonly List<Func<Uri, CancellationToken, Task>> _views = [];

    /// <summary>The API's base URL while connected, else null (commands and the sheet read it at the click).</summary>
    /// <returns>The URL, or null.</returns>
    internal Uri? ApiUrl() => _url;

    /// <summary>
    /// Adds a view the follower re-reads on connect and after every event (§9.2: re-query, never fold). The views are read side by side,
    /// so a view must not count on another view's answer from the same round; one that uses another's state maps it again when that one answers.
    /// </summary>
    /// <param name="view">Reads the view from the API's base URL.</param>
    internal void Follow(Func<Uri, CancellationToken, Task> view) => _views.Add(view);

    private bool _contextMapInitialized;
    private long _contextMapSeen;
    private Uri? _contextMapUrl;
    private int _contextMapConnection = -1;
    private int _connectionEpoch;
    private Func<bool>? _cardsShown;

    /// <summary>Bumped on disconnect or when a different control-plane process/epoch answers, so gated followers re-initialize on reconnect.</summary>
    internal int ConnectionEpoch => Volatile.Read(ref _connectionEpoch);

    /// <summary>
    /// Re-reads the context map (once on connect, on System, or after a context/map/profile event) and every followed view at once (#2775): each read starts here, in the order the views were added, and
    /// the reads overlap; each answer is shown back on this thread. A view that throws stops no other: its exception comes out once every read has ended.
    /// </summary>
    /// <param name="url">The API's base URL.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>A task that completes when every view is shown.</returns>
    internal async Task RefreshViews(Uri url, CancellationToken cancellationToken)
    {
        var mapTask = RefreshContextMap(url, cancellationToken);
        Task[] reads = [mapTask, .. _views.Select(view => Read(view, url, cancellationToken))];
        await Task.WhenAll(reads).ConfigureAwait(true);
        ViewReads++;
        OnChanged(nameof(ViewReads));
    }

    private async Task RefreshContextMap(Uri url, CancellationToken cancellationToken)
    {
        var connection = ConnectionEpoch;
        if (!url.Equals(_contextMapUrl) || connection != _contextMapConnection)
        {
            _contextMapInitialized = false;
        }

        var heard = MapEvents;
        var moved = heard != _contextMapSeen;
        if (_contextMapInitialized && !moved && _cardsShown?.Invoke() != true)
        {
            return;
        }

        if (await ContextMap.TryRefresh(url, cancellationToken).ConfigureAwait(true))
        {
            _contextMapInitialized = true;
            _contextMapSeen = heard;
            _contextMapUrl = url;
            _contextMapConnection = connection;
        }
    }

    // One view's read as a task. The async wrapper is there only for a view that throws before its first await: that faults its own
    // task instead of stopping the views after it, so keep it even though it looks like a plain call.
    private static async Task Read(Func<Uri, CancellationToken, Task> view, Uri url, CancellationToken cancellationToken) =>
        await view(url, cancellationToken).ConfigureAwait(true);

    /// <summary>How many times every followed view has been re-read; a test (or a view) waits on it to know a read, answered or refused, was handled.</summary>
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

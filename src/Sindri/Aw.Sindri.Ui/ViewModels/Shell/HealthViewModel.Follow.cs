namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>
/// One round of re-reads of the followed views (<see cref="HealthViewModel"/>, continued; #2775). Every view reads by itself: a round starts each view that is
/// not reading, waits <see cref="RoundWait"/> for them and then ends, so one read that hangs holds back neither the other views nor the next round.
/// </summary>
internal sealed partial class HealthViewModel
{
    /// <summary>How long a round of re-reads waits for its reads; a read still running then goes on alone, and the next round starts without it.</summary>
    internal static readonly TimeSpan RoundWait = TimeSpan.FromSeconds(1);

    // How many slow background reads run at the same time (InTurn).
    private const int BackgroundReads = 2;

    private readonly List<Followed> _views = [];
    private readonly Lock _turnGate = new();
    private readonly Queue<TaskCompletionSource> _turns = new();
    private int _inTurn;
    private Followed? _map;

    /// <summary>
    /// Adds a view the follower re-reads on connect and after every event (§9.2: re-query, never fold). The views are read side by side,
    /// so a view must not count on another view's answer from the same round; one that uses another's state maps it again when that one answers.
    /// </summary>
    /// <param name="view">Reads the view from the API's base URL.</param>
    internal void Follow(Func<Uri, CancellationToken, Task> view) => _views.Add(new Followed(view));

    /// <summary>As <see cref="Follow"/>, and also re-read at each ping: for what changes with no event.</summary>
    /// <param name="view">Reads the view from the API's base URL.</param>
    /// <param name="when">Asked at each ping whether this one reads; every ping reads when not given.</param>
    internal void FollowOnBeat(Func<Uri, CancellationToken, Task> view, Func<bool>? when = null) => _views.Add(new Followed(view) { OnBeat = true, Due = when });

    /// <summary>Re-reads the views followed on the beat; one still reading is not started a second time.</summary>
    /// <param name="url">The API's base URL.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>A task that completes when the reads have ended.</returns>
    internal Task Beat(Uri url, CancellationToken cancellationToken) =>
        Task.WhenAll(_views.Where(static v => v.OnBeat && v.Due?.Invoke() != false).Select(v => Start(v, url, cancellationToken)));

    /// <summary>
    /// Re-reads the context map (once on connect, on System, or after a context/map/profile event) and every followed view at once (#2775): each read starts here, in the order the views were added, and
    /// the reads overlap; each answer is shown back on this thread. A view still reading for an earlier round is not started again: it reads once more when its answer is in.
    /// The round ends when every read it started has ended, or after <see cref="RoundWait"/>. A view that throws stops no other: its exception comes out once the round's reads have ended.
    /// </summary>
    /// <param name="url">The API's base URL.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>A task that completes when the round has ended.</returns>
    internal async Task RefreshViews(Uri url, CancellationToken cancellationToken)
    {
        _map ??= new Followed(RefreshContextMap);
        Followed[] views = [_map, .. _views];
        var reads = Task.WhenAll(views.Select(view => Start(view, url, cancellationToken)));
        try
        {
            // Reads that answered at once end the round here, with no wait and no hop off this thread: the follower opens the event stream right after.
            if (reads.IsCompleted || await EndedInTime(reads, cancellationToken).ConfigureAwait(true))
            {
                await reads.ConfigureAwait(true);
            }
        }
        finally
        {
            foreach (var view in views.Where(static v => v.Reading is { IsCompleted: true }))
            {
                view.Reading = null;   // its answer, or its exception, belongs to this round
            }
        }

        ViewReads++;
        OnChanged(nameof(ViewReads));
    }

    // True when the round's reads ended within RoundWait. A cancel ends a round whose reads haven't; one whose reads ended is done.
    private async Task<bool> EndedInTime(Task reads, CancellationToken cancellationToken)
    {
        using var waited = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var first = await Task.WhenAny(reads, Task.Delay(RoundWait, clock, waited.Token)).ConfigureAwait(true);
        await waited.CancelAsync().ConfigureAwait(true);
        if (first == reads)
        {
            return true;
        }

        cancellationToken.ThrowIfCancellationRequested();
        return false;
    }

    /// <summary>
    /// Runs a slow background read (the setup list, the Linear changes, the reviews, the sandbox check, the map card) when its turn comes:
    /// at most <see cref="BackgroundReads"/> of them read at the same time, so they never crowd out the open page's read or Needs you.
    /// </summary>
    /// <typeparam name="T">What the read answers.</typeparam>
    /// <param name="read">The read.</param>
    /// <param name="shown">True while the read's page is the one shown: it reads at once, with no turn to wait for.</param>
    /// <returns>The read's answer.</returns>
    internal async Task<T> InTurn<T>(Func<Task<T>> read, bool shown = false)
    {
        if (shown)
        {
            return await read().ConfigureAwait(true);
        }

        await Turn().ConfigureAwait(true);
        try
        {
            return await read().ConfigureAwait(true);
        }
        finally
        {
            PassTurn();
        }
    }

    // The view's read for this round, or a finished task when it is still reading for an earlier one: that read then runs once more for this round.
    // A read left over from an earlier round that threw after its round had ended comes out here.
    private static Task Start(Followed view, Uri url, CancellationToken cancellationToken)
    {
        if (view.Reading is { IsCompleted: false })
        {
            view.Next = (url, cancellationToken);
            return Task.CompletedTask;
        }

        var before = view.Reading;
        view.Reading = ReadUntilCurrent(view, url, cancellationToken);
        return before is { IsFaulted: true } ? Task.WhenAll(before, view.Reading) : view.Reading;
    }

    // Reads the view, and again for as long as a round asked while it read. It stays async also for a view that throws before its first await:
    // that faults its own task instead of stopping the views after it.
    private static async Task ReadUntilCurrent(Followed view, Uri url, CancellationToken cancellationToken)
    {
        view.Next = (url, cancellationToken);
        while (view.Next is { } next)
        {
            view.Next = null;
            try
            {
                await view.Read(next.Url, next.Token).ConfigureAwait(true);
            }
            catch (OperationCanceledException) when (view.Next is not null)
            {
                // The follow that asked for this read ended; a newer round asked since, and the loop reads for it.
            }
        }
    }

    private Task Turn()
    {
        lock (_turnGate)
        {
            if (_inTurn < BackgroundReads)
            {
                _inTurn++;
                return Task.CompletedTask;
            }

            var turn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _turns.Enqueue(turn);
            return turn.Task;
        }
    }

    // The read's turn goes to the one that waited longest; with none waiting it is free again.
    private void PassTurn()
    {
        lock (_turnGate)
        {
            if (_turns.TryDequeue(out var next))
            {
                next.SetResult();
            }
            else
            {
                _inTurn--;
            }
        }
    }

    // A followed view, the read of it that runs now, and the round that asked for it while it ran.
    private sealed class Followed(Func<Uri, CancellationToken, Task> read)
    {
        internal Func<Uri, CancellationToken, Task> Read { get; } = read;

        internal bool OnBeat { get; init; }

        internal Func<bool>? Due { get; init; }

        internal Task? Reading { get; set; }

        internal (Uri Url, CancellationToken Token)? Next { get; set; }
    }
}

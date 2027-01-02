using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Widgets;

/// <summary>
/// Keeps the widgets' file current: it reads the computers, writes what they say and takes a computer out as soon as it is removed or no longer knows this
/// phone. It only reads from a computer and never changes anything there.
/// </summary>
internal sealed class WidgetSnapshotBuilder : IDisposable
{
    /// <summary>How long one refresh may take. iOS gives a silent notification about 30 seconds.</summary>
    internal static readonly TimeSpan Within = TimeSpan.FromSeconds(20);

    /// <summary>A link that comes back more often than this reads only once.</summary>
    internal static readonly TimeSpan Pause = TimeSpan.FromMinutes(1);

    private readonly WidgetSnapshotStore _store;
    private readonly PhoneBook _book;
    private readonly Func<ComputerId, CancellationToken, Task<WidgetRead>> _read;
    private readonly Action _reload;
    private readonly TimeProvider _clock;
#pragma warning disable CA2213 // why: a read under way still uses both after Dispose, and neither holds anything to give back
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _closing = new();
#pragma warning restore CA2213
    private readonly Lock _lock = new();
    private readonly Dictionary<ComputerId, int> _gone = [];
    private readonly Dictionary<ComputerId, DateTimeOffset> _connected = [];

    internal WidgetSnapshotBuilder(WidgetPorts ports, PhoneBook book, Func<ComputerId, CancellationToken, Task<WidgetRead>> read, TimeProvider clock)
    {
        _store = new WidgetSnapshotStore(ports.Storage);
        (_reload, _book, _read, _clock) = (ports.Reload, book, read, clock);
        book.Connected += OnConnected;
        book.AccessGone += OnAccessGone;
        Last = Tidy();
    }

    /// <summary>Gets the last thing that was started by the phone itself, for a test to wait for.</summary>
    internal Task Last { get; private set; }

    /// <summary>Reads one computer, or every one, and writes what they say.</summary>
    /// <param name="only">Which computer, or null for all.</param>
    /// <param name="cancellationToken">Stops the reads. What was read until then is still written.</param>
    /// <returns>True when a computer answered and the widgets have it.</returns>
    internal async Task<bool> Refresh(ComputerId? only, CancellationToken cancellationToken)
    {
        using var late = new CancellationTokenSource(Within, _clock);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, late.Token, _closing.Token);
        var asked = Saved().Where(c => only is null || c.Computer.Id == only);
        var reads = await Task.WhenAll(asked.Select(c => Read(c.Computer, stop.Token))).ConfigureAwait(false);
        return reads.Length > 0
            && await InTurn(() => Write(reads)).ConfigureAwait(false)
            && reads.Any(static r => r.Read.State == WidgetReadState.Answered);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _book.Connected -= OnConnected;
        _book.AccessGone -= OnAccessGone;
        _closing.Cancel();
        _store.Dispose();
    }

    private IEnumerable<SavedComputer> Saved() => _book.Data.Computers.Where(static c => c.HasKey);

    private async Task<Turn> Read(Computer computer, CancellationToken cancellationToken)
    {
        var turn = new Turn(computer.Id, Gone(computer.Id), _clock.GetUtcNow(), new WidgetRead(WidgetReadState.NotAsked));
        return turn with { Read = await _read(computer.Id, cancellationToken).ConfigureAwait(false) };
    }

    // In the gate the book is the truth: a computer that left it while it was being read stays out.
    private async Task<bool> Write(Turn[] turns)
    {
        var stored = await _store.ReadAsync(CancellationToken.None).ConfigureAwait(false);
        var before = stored.IsSuccess ? stored.Value : null;
        List<WidgetComputerSummary> next = [];
        foreach (var saved in Saved())
        {
            var old = before?.Computers.FirstOrDefault(c => string.Equals(c.ComputerId, saved.Computer.Id.Value, StringComparison.Ordinal));
            var turn = Array.Find(turns, t => t.Id == saved.Computer.Id);
            if (Next(saved.Computer, old, turn) is { } summary)
            {
                next.Add(summary);
            }
        }

        if (next.Count == 0)
        {
            return await Wipe(computer: null).ConfigureAwait(false);
        }

        var written = await _store.WriteAsync(WidgetSnapshot.Build(After(before?.AsOf), next), CancellationToken.None).ConfigureAwait(false);
        if (written is not { IsSuccess: true, Value: true })
        {
            return false;
        }

        _reload();
        return true;
    }

    private WidgetComputerSummary? Next(Computer computer, WidgetComputerSummary? old, Turn? turn)
    {
        // An older read never goes over a newer one, and one from before the access ended never comes back.
        if (turn is null || turn.Gone != Gone(computer.Id) || turn.At < old?.AsOf)
        {
            return old;
        }

        var kept = old ?? new WidgetComputerSummary(computer.Id.Value, computer.Name, 0, 0, 0, [], [], [], AsOf: turn.At);
        return turn.Read.State switch
        {
            WidgetReadState.Answered => Answered(kept, turn) with { ComputerName = computer.Name },
            WidgetReadState.Offline => kept with { ComputerName = computer.Name, IsOnline = false },
            WidgetReadState.AccessEnded => null,
            WidgetReadState.NotAsked => old,
            _ => old,
        };
    }

    private static WidgetComputerSummary Answered(WidgetComputerSummary kept, Turn turn)
    {
        var needsYou = turn.Read.NeedsYou ?? new WidgetSection(kept.NeedsYouCount, kept.NeedsYou);
        var reviews = turn.Read.Reviews ?? new WidgetSection(kept.ReviewsWaitingCount, kept.Reviews);
        var boards = turn.Read.Boards ?? new WidgetSection(kept.ActiveBoardsCount, kept.Boards);
        return new WidgetComputerSummary(
            kept.ComputerId, kept.ComputerName, needsYou.Count, reviews.Count, boards.Count, needsYou.Rows, reviews.Rows, boards.Rows, IsOnline: true, turn.At);
    }

    // The store refuses a write that isn't newer, and the phone's clock can be set back.
    private DateTimeOffset After(DateTimeOffset? stored)
    {
        var now = _clock.GetUtcNow();
        return stored >= now ? stored.Value.AddTicks(1) : now;
    }

    // What the last run left behind: the app can be killed between a removal and its wipe.
    private Task<bool> Tidy() => InTurn(async () =>
    {
        var stored = await _store.ReadAsync(CancellationToken.None).ConfigureAwait(false);
        var known = Saved().Select(static c => c.Computer.Id.Value).ToHashSet(StringComparer.Ordinal);
        if (stored.IsError || known.Count == 0)
        {
            return await Wipe(computer: null).ConfigureAwait(false);
        }

        foreach (var left in stored.Value?.Computers.Where(c => !known.Contains(c.ComputerId)).ToList() ?? [])
        {
            _ = await Wipe(left.ComputerId).ConfigureAwait(false);
        }

        return true;
    });

    private async Task<bool> Wipe(string? computer)
    {
        var wiped = await _store.WipeAsync(computer, CancellationToken.None).ConfigureAwait(false);
        _reload();
        return wiped.IsSuccess;
    }

    private void OnAccessGone(ComputerId id)
    {
        lock (_lock)
        {
            _gone[id] = _gone.GetValueOrDefault(id) + 1;
            _ = _connected.Remove(id);
        }

        Last = InTurn(() => Wipe(id.Value));
    }

    private void OnConnected(ComputerId id)
    {
        lock (_lock)
        {
            var now = _clock.GetUtcNow();
            if (_connected.TryGetValue(id, out var at) && now - at < Pause && now >= at)
            {
                return;
            }

            _connected[id] = now;
        }

        Last = Refresh(id, CancellationToken.None);
    }

    private int Gone(ComputerId id)
    {
        lock (_lock)
        {
            return _gone.GetValueOrDefault(id);
        }
    }

    private async Task<bool> InTurn(Func<Task<bool>> work)
    {
        await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            return await work().ConfigureAwait(false);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    private sealed record Turn(ComputerId Id, int Gone, DateTimeOffset At, WidgetRead Read);
}

namespace Aw.Sindri.Ui.ViewModels.Toast;

/// <summary>
/// The toasts that wait for the slot of <see cref="ToastHostViewModel"/>, in the order they show: picks that can still be undone,
/// picks whose window ended while they waited, the failures of an Undo, plain toasts, then the background notice. Within one
/// place the oldest goes first. A countdown runs on while its toast waits: the queue notes when each one came.
/// </summary>
/// <param name="clock">The clock the waiting time is measured by.</param>
internal sealed class ToastQueue(TimeProvider clock)
{
    // A countdown shows whole seconds, so with less than one left there is no Undo to offer.
    private static readonly TimeSpan _leastLeft = TimeSpan.FromSeconds(1);

    private readonly List<Waiting> _waiting = [];

    /// <summary>How many toasts wait.</summary>
    internal int Count => _waiting.Count;

    /// <summary>Adds a toast at its place. A notice takes an older notice's place; a pick's and a failure's are never replaced, also when the pick's window has ended.</summary>
    /// <param name="toast">The toast.</param>
    /// <param name="replacePlain">Whether a pick's or a plain toast drops the plain ones that wait.</param>
    internal void Add(ToastMessage toast, bool replacePlain)
    {
        var place = PlaceOf(toast);
        if (place == Place.Notice)
        {
            _ = _waiting.RemoveAll(static w => PlaceOf(w.Toast) == Place.Notice);
        }
        else if (replacePlain)
        {
            DropPlain();
        }

        var behind = _waiting.FindIndex(w => PlaceOf(w.Toast) > place);
        _waiting.Insert(behind < 0 ? _waiting.Count : behind, new Waiting(toast, clock.GetTimestamp()));
    }

    /// <summary>Drops the plain toasts that wait. Picks, the failures of an Undo and the background notice stay.</summary>
    internal void DropPlain() => _ = _waiting.RemoveAll(static w => PlaceOf(w.Toast) == Place.Plain);

    /// <summary>Takes the next toast out, or null when none may show. One whose countdown ended while it waited comes out as a plain toast without Undo.</summary>
    /// <param name="undoablePicksOnly">Whether only a pick that can still be undone may show now.</param>
    /// <returns>The toast and what is left of its countdown (null for none), or null.</returns>
    internal (ToastMessage Toast, TimeSpan? Left)? Take(bool undoablePicksOnly)
    {
        var now = clock.GetTimestamp();   // once, so a pick taken as undoable still is when it comes out
        var at = _waiting.FindIndex(w => PlaceOf(w.Toast) == Place.Pick && !HasEnded(LeftOf(w, now)));
        if (at < 0 && (undoablePicksOnly || _waiting.Count == 0))
        {
            return null;
        }

        at = Math.Max(at, 0);   // no pick can be undone: the line is in order, ended picks first
        var next = _waiting[at];
        _waiting.RemoveAt(at);
        var left = LeftOf(next, now);
        return HasEnded(left) ? (next.Toast with { Undo = null, Kind = ToastKind.Normal, CountdownSeconds = null }, null) : (next.Toast, left);
    }

    private static bool HasEnded(TimeSpan? left) => left < _leastLeft;

    private TimeSpan? LeftOf(Waiting waiting, long now) =>
        waiting.Toast.CountdownSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) - clock.GetElapsedTime(waiting.Since, now) : null;

    private static Place PlaceOf(ToastMessage toast) => toast switch
    {
        { Kind: ToastKind.Pick } => Place.Pick,
        { IsUndoFailure: true } => Place.Failure,
        { WaitsForUndo: true } => Place.Notice,
        _ => Place.Plain,
    };

    private enum Place
    {
        Pick,
        Failure,
        Plain,
        Notice,
    }

    // Since: the clock's timestamp when the toast started to wait.
    private sealed record Waiting(ToastMessage Toast, long Since);
}

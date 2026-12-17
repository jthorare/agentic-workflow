namespace Aw.Sindri.Ui.ViewModels.Toast;

/// <summary>
/// The toasts that wait for the slot of <see cref="ToastHostViewModel"/>, in the order they show: picks, the failures of an Undo,
/// plain toasts, then the background notice. Within one place the oldest goes first.
/// </summary>
internal sealed class ToastQueue
{
    private readonly List<ToastMessage> _waiting = [];

    /// <summary>How many toasts wait.</summary>
    internal int Count => _waiting.Count;

    /// <summary>Adds a toast at its place. A notice takes an older notice's place; a pick's and a failure's are never replaced.</summary>
    /// <param name="toast">The toast.</param>
    /// <param name="replacePlain">Whether a pick's or a plain toast drops the plain ones that wait.</param>
    internal void Add(ToastMessage toast, bool replacePlain)
    {
        var place = PlaceOf(toast);
        if (place == Place.Notice)
        {
            _ = _waiting.RemoveAll(static t => PlaceOf(t) == Place.Notice);
        }
        else if (replacePlain)
        {
            _ = _waiting.RemoveAll(static t => PlaceOf(t) == Place.Plain);
        }

        var behind = _waiting.FindIndex(t => PlaceOf(t) > place);
        _waiting.Insert(behind < 0 ? _waiting.Count : behind, toast);
    }

    /// <summary>Takes the next toast out, or null when none may show.</summary>
    /// <param name="picksOnly">Whether only a pick's toast may show now.</param>
    /// <returns>The toast, or null.</returns>
    internal ToastMessage? Take(bool picksOnly)
    {
        if (_waiting.Count == 0 || (picksOnly && PlaceOf(_waiting[0]) != Place.Pick))
        {
            return null;
        }

        var next = _waiting[0];
        _waiting.RemoveAt(0);
        return next;
    }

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
}

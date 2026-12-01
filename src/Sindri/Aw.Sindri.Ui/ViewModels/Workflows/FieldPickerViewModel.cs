using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>
/// The "/" field picker of one step field (#3033): the rows it offers, the filter typed after the slash, the selected row and the edit that picking makes. It opens when "/" is typed
/// into an empty field or right after "{{" (never inside a URL or "owner/repo"), or when a fix asks for it; Esc closes only the picker.
/// </summary>
internal sealed class FieldPickerViewModel : ObservableObject
{
    /// <summary>True when the field reads bare references ("agent.drifted", a condition's "when") instead of "{{agent.drifted}}".</summary>
    internal bool Bare { get; init; }

    /// <summary>Makes the rows when the picker opens, and a task that completes when their values are filled in; the editor sets it.</summary>
    internal Func<(IReadOnlyList<FieldPickerRowViewModel> Rows, Task Filled)>? Source { get; set; }

    /// <summary>The rows that match the filter, in order.</summary>
    public ObservableCollection<FieldPickerRowViewModel> Rows { get; } = [];

    /// <summary>True while the picker shows.</summary>
    public bool IsOpen { get; private set => Set(ref field, value); }

    /// <summary>The row Enter picks, or null when no row matches.</summary>
    public FieldPickerRowViewModel? Selected { get; private set => Set(ref field, value); }

    /// <summary>True while the last run's values are on the way: the names show already.</summary>
    public bool IsLoading { get; private set => Set(ref field, value); }

    /// <summary>True when the picker is open and no row matches.</summary>
    public bool IsEmpty => IsOpen && Rows.Count == 0;

    /// <summary>The picker's heading.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string Heading => Labels.WfPickerHeading;

    /// <summary>The line shown when no row matches.</summary>
    public string EmptyText => Labels.WfPickerEmpty;

    /// <summary>The note shown while values are on the way.</summary>
    public string LoadingText => Labels.WfPickerLoading;
#pragma warning restore CA1822, MA0041

    /// <summary>Completes when the last values were read into the rows of the picker's latest opening (tests await it).</summary>
    internal Task Filled { get; private set; } = Task.CompletedTask;

    /// <summary>True when a "/" typed at <paramref name="slashAt"/> may open the picker: the field is empty around it, or it follows "{{" (never for a bare field).</summary>
    /// <param name="text">The field's text with the slash in it.</param>
    /// <param name="slashAt">Where the slash is.</param>
    /// <param name="bare">True for a field that takes bare references.</param>
    /// <returns>True when the picker opens.</returns>
    internal static bool Opens(string text, int slashAt, bool bare)
    {
        _ = (text, slashAt, bare);
        throw new NotSupportedException();
    }

    /// <summary>Opens the picker for a "/" just typed: the caret sits right after it.</summary>
    /// <param name="text">The field's text with the slash in it.</param>
    /// <param name="caret">The caret, after the slash.</param>
    /// <returns>True when the picker opened.</returns>
    internal bool TryOpen(string text, int caret)
    {
        _ = (text, caret, Rows);
        throw new NotSupportedException();
    }

    /// <summary>Opens the picker at the caret with nothing typed (a fix asked for it).</summary>
    /// <returns>True when the picker opened.</returns>
    internal bool OpenAtCaret()
    {
        _ = Rows;
        throw new NotSupportedException();
    }

    /// <summary>The field's text changed: filters the rows by what follows the slash, or closes the picker when the slash is gone.</summary>
    /// <param name="text">The field's text.</param>
    internal void Track(string text)
    {
        _ = (text, Rows);
        throw new NotSupportedException();
    }

    /// <summary>Moves the selection; it stops at the first and the last row.</summary>
    /// <param name="delta">-1 for up, 1 for down.</param>
    internal void Move(int delta)
    {
        _ = (delta, Rows);
        throw new NotSupportedException();
    }

    /// <summary>Closes the picker.</summary>
    /// <returns>True when it was open, so the key that closed it is spent.</returns>
    internal bool Close()
    {
        _ = Rows;
        throw new NotSupportedException();
    }

    /// <summary>Puts the selected row's reference in the text and closes the picker.</summary>
    /// <param name="text">The field's text.</param>
    /// <param name="caret">The caret; used only when a fix opened the picker.</param>
    /// <returns>The new text and caret, or null when no row is selected.</returns>
    internal FieldPickerEdit? Complete(string text, int caret)
    {
        _ = (text, caret, Rows);
        throw new NotSupportedException();
    }
}

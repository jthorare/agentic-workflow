using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>
/// The "/" field picker of one step field (#3033): the rows it offers, the filter typed after the slash, the selected row and the edit that picking makes. It opens when "/" is typed
/// at the start of a field or after whitespace with nothing but whitespace after it, or right after "{{" (never glued to a character, as in a URL or "owner/repo"), or when a fix asks for it; Esc closes only the picker.
/// </summary>
internal sealed class FieldPickerViewModel : ObservableObject
{
    private int _anchor = -1;   // where the typed "/" sits in the field's text; -1 when a fix opened the picker and nothing was typed
    private int _openings;   // counts openings: a value read that ends after the picker closed or reopened changes nothing
    private List<FieldPickerRowViewModel> _all = [];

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

    /// <summary>True when a "/" typed at <paramref name="slashAt"/> may open the picker: it starts the field or follows whitespace with only whitespace after it, or it follows "{{" (never for a bare field).</summary>
    /// <param name="text">The field's text with the slash in it.</param>
    /// <param name="slashAt">Where the slash is.</param>
    /// <param name="bare">True for a field that takes bare references.</param>
    /// <returns>True when the picker opens.</returns>
    internal static bool Opens(string text, int slashAt, bool bare)
    {
        if (slashAt < 0 || slashAt >= text.Length || text[slashAt] != '/')
        {
            return false;
        }

        var before = text[..slashAt];
        var startsWord = before.Length == 0 || char.IsWhiteSpace(before[^1]);   // a slash glued to the character before it ("https:/", "owner/") is text
        return (startsWord && string.IsNullOrWhiteSpace(text[(slashAt + 1)..])) || (!bare && before.TrimEnd().EndsWith("{{", StringComparison.Ordinal));
    }

    /// <summary>Opens the picker for a "/" just typed: the caret sits right after it.</summary>
    /// <param name="text">The field's text with the slash in it.</param>
    /// <param name="caret">The caret, after the slash.</param>
    /// <returns>True when the picker opened.</returns>
    internal bool TryOpen(string text, int caret)
    {
        if (!Opens(text, caret - 1, Bare))
        {
            return false;
        }

        _anchor = caret - 1;
        Show();
        return true;
    }

    /// <summary>Opens the picker at the caret with nothing typed (a fix asked for it).</summary>
    /// <returns>True when the picker opened.</returns>
    internal bool OpenAtCaret()
    {
        _anchor = -1;
        Show();
        return true;
    }

    /// <summary>The field's text changed: filters the rows by what follows the slash, or closes the picker when the slash is gone. A picker a fix opened has no slash to follow, so any text change closes it (picking closes it before the text changes).</summary>
    /// <param name="text">The field's text.</param>
    internal void Track(string text)
    {
        if (!IsOpen)
        {
            return;
        }

        if (_anchor < 0 || _anchor >= text.Length || text[_anchor] != '/')
        {
            _ = Close();
            return;
        }

        Apply(FilterOf(text));
    }

    /// <summary>Moves the selection; it stops at the first and the last row.</summary>
    /// <param name="delta">-1 for up, 1 for down.</param>
    internal void Move(int delta)
    {
        if (Rows.Count == 0)
        {
            return;
        }

        var at = Selected is null ? 0 : Rows.IndexOf(Selected);
        Select(Rows[Math.Clamp(at + delta, 0, Rows.Count - 1)]);
    }

    /// <summary>Selects a row a click chose, so the pick that follows writes it.</summary>
    /// <param name="row">A row of the picker; any other is ignored.</param>
    internal void Choose(FieldPickerRowViewModel row)
    {
        if (Rows.Contains(row))
        {
            Select(row);
        }
    }

    /// <summary>Closes the picker.</summary>
    /// <returns>True when it was open, so the key that closed it is spent.</returns>
    internal bool Close()
    {
        var wasOpen = IsOpen;
        _openings++;
        (_anchor, _all) = (-1, []);
        Rows.Clear();
        (Selected, IsLoading, IsOpen) = (null, false, false);
        OnChanged(nameof(IsEmpty));
        return wasOpen;
    }

    /// <summary>Puts the selected row's reference in the text and closes the picker.</summary>
    /// <param name="text">The field's text.</param>
    /// <param name="caret">The caret; used only when a fix opened the picker.</param>
    /// <returns>The new text and caret, or null when no row is selected.</returns>
    internal FieldPickerEdit? Complete(string text, int caret)
    {
        if (Selected is not { } row)
        {
            return null;
        }

        var slash = _anchor >= 0 && _anchor < text.Length && text[_anchor] == '/';
        var start = slash ? _anchor : Math.Clamp(caret, 0, text.Length);
        var end = slash ? _anchor + 1 + FilterOf(text).Length : start;   // the slash and what was typed after it are replaced
        _ = Close();
        var before = text[..start];
        if (!slash && before.Length > 0 && !char.IsWhiteSpace(before[^1]) && !before.EndsWith('{'))
        {
            before += " ";   // a fix put the picker at the caret: the reference does not stick to the word before it (the caret moves with it)
        }

        return Insert(before, text[end..], row.Reference);
    }

    private FieldPickerEdit Insert(string before, string after, string reference)
    {
        if (Bare)
        {
            return new FieldPickerEdit(before + reference + after, before.Length + reference.Length);
        }

        if (!before.TrimEnd().EndsWith("{{", StringComparison.Ordinal))
        {
            var written = "{{" + reference + "}}";
            return new FieldPickerEdit(before + written + after, before.Length + written.Length);
        }

        // after "{{": finish the reference instead of nesting a second pair; braces already closed after the caret are kept
        var rest = after.TrimStart();
        var gap = after.Length - rest.Length;
        return rest.StartsWith("}}", StringComparison.Ordinal)
            ? new FieldPickerEdit(before + reference + after, before.Length + reference.Length + gap + 2)
            : new FieldPickerEdit(before + reference + "}}" + after, before.Length + reference.Length + 2);
    }

    // What was typed after the slash: up to the next space or closing brace.
    private string FilterOf(string text)
    {
        var length = 0;
        while (_anchor + 1 + length < text.Length && !char.IsWhiteSpace(text[_anchor + 1 + length]) && text[_anchor + 1 + length] != '}')
        {
            length++;
        }

        return text[(_anchor + 1)..(_anchor + 1 + length)];
    }

    private void Show()
    {
        IReadOnlyList<FieldPickerRowViewModel> rows = [];
        var filled = Task.CompletedTask;
        if (Source is { } source)
        {
            (rows, filled) = source();
        }

        var opening = ++_openings;
        _all = [.. rows];
        IsLoading = !filled.IsCompleted;
        Filled = Settle(filled, opening);
        Apply(string.Empty);
        IsOpen = true;
        OnChanged(nameof(IsEmpty));
    }

    private async Task Settle(Task filled, int opening)
    {
        await filled.ConfigureAwait(true);
        if (opening == _openings)
        {
            IsLoading = false;
        }
    }

    private void Apply(string filter)
    {
        var shown = _all.Where(r => filter.Length == 0 || Matches(r, filter)).ToList();
        Rows.Clear();
        foreach (var row in shown)
        {
            Rows.Add(row);
        }

        Select(Selected is { } kept && shown.Contains(kept) ? kept : shown.Count > 0 ? shown[0] : null);
        OnChanged(nameof(IsEmpty));
    }

    private static bool Matches(FieldPickerRowViewModel row, string filter) =>
        row.StepTitle.Contains(filter, StringComparison.OrdinalIgnoreCase) || row.Field.Contains(filter, StringComparison.OrdinalIgnoreCase) || row.Reference.Contains(filter, StringComparison.OrdinalIgnoreCase);

    private void Select(FieldPickerRowViewModel? row)
    {
        foreach (var each in _all)
        {
            each.IsSelected = ReferenceEquals(each, row);
        }

        Selected = row;
    }
}

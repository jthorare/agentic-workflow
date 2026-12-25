using System.Collections.ObjectModel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Board icon, column editing and menu-bar add-card state (<see cref="BoardHubViewModel"/>, continued; issue 6105).</summary>
internal sealed partial class BoardHubViewModel
{
    private static readonly IReadOnlyList<string> _iconChoices = ["📋", "🚀", "🐛", "⚡", "🎯", "🔧", "📦", "✨"];
    private bool _savingLayout;
    private bool _pendingAddCard;
    private string _draftedName = string.Empty;                  // the stored name, icon and columns the drafts were filled from
    private string _draftedIcon = string.Empty;
    private IReadOnlyList<string> _draftedColumns = [];

    public string BoardIcon { get; private set { if (!string.Equals(field, value, StringComparison.Ordinal)) { Set(ref field, value); OnChanged(nameof(BoardDisplayName)); } } } = string.Empty;
    public string BoardDisplayName => BoardIcon.Length > 0 ? $"{BoardIcon} {BoardName}" : BoardName;
    public string DraftIcon { get; set => Set(ref field, value); } = string.Empty;
    public string DraftName { get; set => Set(ref field, value); } = string.Empty;
    public ObservableCollection<BoardColumnEditItem> EditableColumns { get; } = [];
    public string NewColumnName { get; set => Set(ref field, value); } = string.Empty;
    public string ColumnsError { get; private set { if (!string.Equals(field, value, StringComparison.Ordinal)) { Set(ref field, value); OnChanged(nameof(HasColumnsError)); } } } = string.Empty;
    public bool HasColumnsError => ColumnsError.Length > 0;
    public string NameError { get; private set { if (!string.Equals(field, value, StringComparison.Ordinal)) { Set(ref field, value); OnChanged(nameof(HasNameError)); } } } = string.Empty;
    public bool HasNameError => NameError.Length > 0;
    public bool CanSaveLayout => !_savingLayout && !string.IsNullOrWhiteSpace(_board);

#pragma warning disable CA1822, MA0041 // fixed choices are a property because the view binds them
    public IReadOnlyList<string> IconChoices => _iconChoices;
#pragma warning restore CA1822, MA0041

    internal Task SetIconAsync(string? icon, CancellationToken cancellationToken)
    {
        var clean = BoardText.Clean(icon);
        return RunLayoutWriteAsync(new SetBoardLayoutBody(Icon: clean.Length > 0 ? clean : null, SetIcon: true), "set the board icon",
            updated => { DraftIcon = _draftedIcon = BoardText.Clean(updated.Icon); return DraftIcon.Length > 0 ? Labels.BoardSettingsIconSaved : Labels.BoardSettingsIconCleared; }, reloadBindings: false, cancellationToken);
    }

    internal Task SaveColumnsAsync(CancellationToken cancellationToken) =>
        EditableColumns.Count == 0 ? Task.CompletedTask : RunLayoutWriteAsync(
            new SetBoardLayoutBody(Columns: [.. EditableColumns.Select(static c => BoardText.Clean(c.Name))], Renames: BuildRenames()),
            "update columns", static _ => Labels.BoardSettingsColumnsSaved, reloadBindings: true, cancellationToken);

    internal Task SaveNameAsync(CancellationToken cancellationToken)
    {
        var name = BoardText.Clean(DraftName);
        return name.Length == 0 ? Task.CompletedTask : RunLayoutWriteAsync(
            new SetBoardLayoutBody(Name: name), "rename the board",
            updated => { DraftName = _draftedName = BoardText.Clean(updated.Name); return Labels.BoardSettingsNameSaved; }, reloadBindings: false, cancellationToken);
    }

    internal void AddDraftColumn()
    {
        var name = BoardText.Clean(NewColumnName);
        if (name.Length == 0) { return; }
        EditableColumns.Add(new BoardColumnEditItem(originalName: null, name));
        NewColumnName = string.Empty;
        SyncColumnButtons();
    }

    internal void MoveDraftColumn(BoardColumnEditItem item, int delta)
    {
        var i = EditableColumns.IndexOf(item);
        if (i < 0 || i + delta < 0 || i + delta >= EditableColumns.Count) { return; }
        EditableColumns.Move(i, i + delta);
        SyncColumnButtons();
    }

    internal void RemoveDraftColumn(BoardColumnEditItem item) { if (EditableColumns.Count > 1 && EditableColumns.Remove(item)) { SyncColumnButtons(); } }
    internal void BeginAddCardFromMenu() { _pendingAddCard = true; ApplyPendingMenuAddCard(); }

    private async Task RunLayoutWriteAsync(SetBoardLayoutBody body, string action, Func<BoardRowView, string> okText, bool reloadBindings, CancellationToken cancellationToken)
    {
        if (_savingLayout || _board is not { } boardId || _url is not { } url) { return; }
        _savingLayout = true;
        OnChanged(nameof(CanSaveLayout));
        (SettingsError, SettingsStatus, NameError, ColumnsError) = (string.Empty, string.Empty, string.Empty, string.Empty);
        try
        {
            var updated = await _api.SetBoardLayout(url, boardId, body, cancellationToken).ConfigureAwait(true);
            if (updated.IsError) { RefuseLayout(body, Labels.BoardActionFailed(action, updated.Error)); return; }
            SettingsStatus = updated.Value.Board is { } row ? okText(row) : string.Empty;
            await Refresh(url, cancellationToken).ConfigureAwait(true);
            if (body.Columns is not null) { SyncSavedColumns(); }   // the saved names are the originals of the next rename
            if (reloadBindings) { await LoadBoardBindingsAsync(url, boardId, _asked, cancellationToken).ConfigureAwait(true); }
        }
        finally { _savingLayout = false; OnChanged(nameof(CanSaveLayout)); }
    }

    // why: the refusal is said beside what was saved, not at the foot of the panel, and a column the board still has is listed again
    private void RefuseLayout(SetBoardLayoutBody body, string said)
    {
        if (body.Columns is null) { NameError = said; return; }
        for (var i = 0; i < _draftedColumns.Count; i++)
        {
            var stored = _draftedColumns[i];
            if (!EditableColumns.Any(c => string.Equals(c.OriginalName, stored, StringComparison.Ordinal))) { EditableColumns.Insert(Math.Min(i, EditableColumns.Count), new BoardColumnEditItem(stored, stored)); }
        }
        SyncColumnButtons();
        ColumnsError = said;
    }

    // why: a name typed and not saved yet stays when the columns are saved
    private void SyncSavedColumns()
    {
        var typed = string.Equals(DraftName, _draftedName, StringComparison.Ordinal) ? null : DraftName;
        SyncSettingsLayout();
        DraftName = typed ?? DraftName;
    }

    private void ApplyPendingMenuAddCard() { if (!_pendingAddCard || Columns.Count == 0) { return; } _pendingAddCard = false; (Columns.FirstOrDefault(static c => c.IsTodo) ?? Columns[0]).BeginAddCard(); }
    private void SyncSettingsLayout() { (NameError, ColumnsError) = (string.Empty, string.Empty); (DraftName, DraftIcon, NewColumnName) = (BoardName, BoardIcon, string.Empty); (_draftedName, _draftedIcon, _draftedColumns) = (BoardName, BoardIcon, [.. _boardColumns]); EditableColumns.Clear(); foreach (var col in _boardColumns) { EditableColumns.Add(new BoardColumnEditItem(col, col)); } SyncColumnButtons(); OnChanged(nameof(CanSaveLayout)); }
    private void ClearSettingsLayout() { (NameError, ColumnsError) = (string.Empty, string.Empty); (BoardIcon, DraftName, DraftIcon, NewColumnName) = (string.Empty, string.Empty, string.Empty, string.Empty); (_draftedName, _draftedIcon, _draftedColumns) = (string.Empty, string.Empty, []); EditableColumns.Clear(); OnChanged(nameof(BoardDisplayName)); }
    // a re-read fills the fields again only when the board's name, icon or columns changed and nobody has typed in them
    private void FollowSettingsLayout()
    {
        var stored = !string.Equals(BoardName, _draftedName, StringComparison.Ordinal) || !string.Equals(BoardIcon, _draftedIcon, StringComparison.Ordinal) || !_boardColumns.SequenceEqual(_draftedColumns, StringComparer.Ordinal);
        var untouched = string.Equals(DraftName, _draftedName, StringComparison.Ordinal) && string.Equals(DraftIcon, _draftedIcon, StringComparison.Ordinal) && NewColumnName.Length == 0
            && EditableColumns.Select(static c => c.Name).SequenceEqual(_draftedColumns, StringComparer.Ordinal)
            && EditableColumns.Select(static c => c.OriginalName).SequenceEqual(_draftedColumns, StringComparer.Ordinal);
        if (stored && untouched) { SyncSettingsLayout(); }
    }

    private void SyncColumnButtons() { for (var i = 0; i < EditableColumns.Count; i++) { (EditableColumns[i].CanMoveUp, EditableColumns[i].CanMoveDown, EditableColumns[i].CanRemove) = (i > 0, i < EditableColumns.Count - 1, EditableColumns.Count > 1); } }
    private Dictionary<string, string>? BuildRenames() => EditableColumns.Where(static c => c.OriginalName is not null && BoardText.Clean(c.Name) is { Length: > 0 } n && !string.Equals(c.OriginalName, n, StringComparison.Ordinal)).ToDictionary(static c => c.OriginalName!, static c => BoardText.Clean(c.Name), StringComparer.Ordinal) is { Count: > 0 } map ? map : null; // why: filtered to non-null OriginalName above
}

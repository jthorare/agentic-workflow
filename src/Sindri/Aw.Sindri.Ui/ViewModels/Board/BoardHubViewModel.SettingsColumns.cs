using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Renaming a column in Board Settings (<see cref="BoardHubViewModel"/>, continued; issue 6105).</summary>
internal sealed partial class BoardHubViewModel
{
    // why: the server moves cards into these by name, so a renamed one gets no automatic moves
    private static readonly string[] _namedColumns = ["Backlog", "To Do", "In Progress", "Drafts", "In Review", "Done"];

    /// <summary>The board's own columns, as the rename picker offers them.</summary>
    public IReadOnlyList<string> RenameColumnChoices { get; private set => Set(ref field, value); } = [];

    /// <summary>The column to rename, or none.</summary>
    public string? DraftRenameColumn
    {
        get;
        set { Set(ref field, value); OnChanged(nameof(ColumnNote)); OnChanged(nameof(HasColumnNote)); OnChanged(nameof(CanRenameColumn)); }
    }

    /// <summary>The new name typed for it.</summary>
    public string DraftColumnName { get; set { Set(ref field, value); OnChanged(nameof(CanRenameColumn)); } } = string.Empty;

    /// <summary>What a rename of the picked column stops, or empty; read before the save.</summary>
    public string ColumnNote => _namedColumns.FirstOrDefault(c => string.Equals(c, DraftRenameColumn, StringComparison.OrdinalIgnoreCase)) is { } named
        ? Labels.BoardSettingsColumnNamed(named)
        : string.Empty;

    /// <summary>Whether <see cref="ColumnNote"/> has something to say.</summary>
    public bool HasColumnNote => ColumnNote.Length > 0;

    /// <summary>Why the last column rename was refused, or empty.</summary>
    public string ColumnError { get; private set { Set(ref field, value); OnChanged(nameof(HasColumnError)); } } = string.Empty;

    /// <summary>Whether <see cref="ColumnError"/> has something to say.</summary>
    public bool HasColumnError => ColumnError.Length > 0;

    /// <summary>Whether a column is picked, a different name is typed and nothing is being saved.</summary>
    public bool CanRenameColumn => !_savingLayout && DraftRenameColumn is { } from
        && BoardText.Clean(DraftColumnName) is { Length: > 0 } to && !string.Equals(from, to, StringComparison.Ordinal);

    internal async Task RenameColumnAsync(CancellationToken cancellationToken)
    {
        if (!CanRenameColumn || DraftRenameColumn is not { } from || _board is not { } boardId || _url is not { } url)
        {
            return;
        }

        var to = BoardText.Clean(DraftColumnName);
        SetSavingLayout(saving: true);
        (SettingsError, SettingsStatus, ColumnError) = (string.Empty, string.Empty, string.Empty);
        try
        {
            var updated = await _api.SetBoardLayout(url, boardId, new SetBoardLayoutBody(Column: new BoardColumnRenameBody(from, to)), cancellationToken).ConfigureAwait(true);
            // why: read again also after a refusal: somebody may have changed the columns, and the picker must show what is there now
            await Refresh(url, cancellationToken).ConfigureAwait(true);
            if (!string.Equals(_board, boardId, StringComparison.Ordinal))
            {
                return;
            }

            ShowRenameChoices(updated.IsError ? from : to);
            if (updated.IsError)
            {
                ColumnError = Labels.BoardActionFailed("rename the column", updated.Error);
                return;
            }

            (DraftColumnName, SettingsStatus) = (string.Empty, Labels.BoardSettingsColumnSaved);
            await LoadBoardBindingsAsync(url, boardId, _asked, cancellationToken).ConfigureAwait(true);
            EnsureDraftDefaults();
        }
        finally
        {
            SetSavingLayout(saving: false);
        }
    }

    private void FillColumnDrafts()
    {
        (ColumnError, DraftColumnName) = (string.Empty, string.Empty);
        ShowRenameChoices(pick: null);
    }

    // why: the list is replaced, which empties the picker, so the pick is set after it
    private void ShowRenameChoices(string? pick)
    {
        RenameColumnChoices = [.. _boardColumns];
        DraftRenameColumn = RenameColumnChoices.FirstOrDefault(c => string.Equals(c, pick, StringComparison.OrdinalIgnoreCase));
    }

    private void SetSavingLayout(bool saving)
    {
        _savingLayout = saving;
        OnChanged(nameof(CanSaveLayout));
        OnChanged(nameof(CanRenameColumn));
    }
}

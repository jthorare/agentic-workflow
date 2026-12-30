using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The card's own fields as Sindri last had them (issue 5808), so a redraw keeps what is being typed and a save sends only what changed.</summary>
internal sealed partial class BoardCardViewModel
{
    private (string Notes, string Priority, string Due, string Labels) _saved = (string.Empty, "None", string.Empty, string.Empty);
    private string _savedTitle = string.Empty;

    /// <summary>The title as it is being edited.</summary>
    public string TitleText { get; set => Set(ref field, value ?? string.Empty); } = string.Empty;

    /// <summary>True for a stored card, the only one that has a title of its own.</summary>
    public bool CanRename => !IsPrOnly && !IsSessionOnly;

    /// <summary>True when a Linear issue owns the title.</summary>
    public bool IsTitleFromIssue { get; private set => Set(ref field, value); }

    /// <summary>True when the box holds a title that was not sent.</summary>
    public bool HasTypedTitle => !string.Equals(TitleText, KnownTitle, StringComparison.Ordinal);

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>Why the title can't be changed.</summary>
    public string TitleFromIssueText => Labels.BoardDetailTitleFromIssue;
#pragma warning restore CA1822, MA0041

    /// <summary>True when the notes differ from what Sindri has.</summary>
    public bool HasUnsavedNotes => !string.Equals(Notes, _saved.Notes, StringComparison.Ordinal);

    /// <summary>True when the notes state line should be shown.</summary>
    public bool ShowsNotesState => HasNotes || HasUnsavedNotes;

    /// <summary>Whether the notes are saved or not saved yet.</summary>
    public string NotesStateText => HasUnsavedNotes ? Labels.BoardNotesUnsaved : Labels.BoardNotesSaved;

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>Label for the Save notes button.</summary>
    public string NotesSaveText => Labels.BoardNotesSave;
#pragma warning restore CA1822, MA0041

    /// <summary>Shows why a save failed on the card.</summary>
    internal void ShowProblem(string text) => NoteText = text;

    /// <summary>What was typed and not yet saved, or null.</summary>
    internal SetBoardCardDetailsBody? UnsavedDetails(string card)
    {
        var body = new SetBoardCardDetailsBody(card, Unsaved(Notes, _saved.Notes), Unsaved(Priority, _saved.Priority), Unsaved(DueText, _saved.Due), Unsaved(LabelsText, _saved.Labels));
        return body is { Notes: null, Priority: null, Due: null, Labels: null } ? null : body;
    }

    /// <summary>A new title waiting to be sent, or null. It goes by itself, so a refused one never holds back the other fields.</summary>
    internal SetBoardCardDetailsBody? UnsavedTitle(string card) =>
        string.IsNullOrWhiteSpace(TitleText) || Unsaved(TitleText, KnownTitle) is not { } title ? null : new(card, Notes: null, Priority: null, Due: null, Labels: null, Title: title);

    /// <summary>The title on its way to Sindri, or null.</summary>
    internal string? SendingTitle { get; set; }

    // why: a title on its way is what Sindri will have, so going back to the older one would send it again
    private string KnownTitle => SendingTitle ?? _savedTitle;

    /// <summary>Puts the title Sindri has, or is being sent, back in the box.</summary>
    internal void RestoreTitle() => TitleText = KnownTitle;

    /// <summary>Marks the sent fields as stored.</summary>
    internal void DetailsSaved(SetBoardCardDetailsBody sent)
    {
        _saved = (sent.Notes ?? _saved.Notes, sent.Priority ?? _saved.Priority, sent.Due ?? _saved.Due, sent.Labels ?? _saved.Labels);
        _savedTitle = sent.Title ?? _savedTitle;
        NotesStateChanged();
    }

    // a field with unsaved typing keeps it
    private void DrawDetails(BoardCardRowView row)
    {
        var served = (Notes: row.Notes ?? string.Empty, Priority: row.Priority ?? "None", Due: row.Due ?? string.Empty, Labels: row.Labels ?? string.Empty);
        var was = _saved;
        _saved = served;
        if (string.Equals(Notes, was.Notes, StringComparison.Ordinal))
        {
            Notes = served.Notes;
        }

        if (string.Equals(Priority, was.Priority, StringComparison.Ordinal))
        {
            Priority = served.Priority;
        }

        if (string.Equals(DueText, was.Due, StringComparison.Ordinal))
        {
            DueText = served.Due;
        }

        if (string.Equals(LabelsText, was.Labels, StringComparison.Ordinal))
        {
            LabelsText = served.Labels;
        }

        DrawTitle(row);
        NotesStateChanged();
    }

    private void DrawTitle(BoardCardRowView row)
    {
        IsTitleFromIssue = string.Equals(row.Source?.Kind, "linear", StringComparison.Ordinal);
        var title = BoardText.Clean(row.Title);
        if (string.Equals(TitleText, _savedTitle, StringComparison.Ordinal))
        {
            TitleText = title;
        }

        _savedTitle = title;
    }

    private void NotesStateChanged()
    {
        OnChanged(nameof(HasUnsavedNotes));
        OnChanged(nameof(ShowsNotesState));
        OnChanged(nameof(NotesStateText));
    }

    private static string? Unsaved(string typed, string saved) => string.Equals(typed, saved, StringComparison.Ordinal) ? null : typed;
}

using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The card's own fields as Sindri last had them (issue 5808), so a redraw keeps what is being typed and a save sends only what changed.</summary>
internal sealed partial class BoardCardViewModel
{
    private (string Notes, string Priority, string Due, string Labels) _saved = (string.Empty, "None", string.Empty, string.Empty);
    private string _savedTitle = string.Empty;
    private SetBoardCardDetailsBody? _waiting;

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

    /// <summary>The fields on their way to Sindri, or null. A card sends one save at a time.</summary>
    internal SetBoardCardDetailsBody? Sending { get; set; }

    /// <summary>The request of the last save, done or not, for the quit to wait for.</summary>
    internal Task OnItsWay { get; set; } = Task.CompletedTask;

    /// <summary>True while a read is put into the boxes. They change one by one, so nothing is saved from them then.</summary>
    internal bool IsDrawing { get; private set; }

    // why: the newest value of a field is what Sindri will have, so only what differs from it is news
    private string KnownTitle => _waiting?.Title ?? Sending?.Title ?? _savedTitle;

    /// <summary>Puts what was typed in line to be sent. A newer value of a field takes the place of the one that waits.</summary>
    internal void LineUp(string card)
    {
        var title = string.IsNullOrWhiteSpace(TitleText) ? null : Unsaved(TitleText, KnownTitle);
        _waiting = new(
            card,
            Unsaved(Notes, _waiting?.Notes ?? Sending?.Notes ?? _saved.Notes) ?? _waiting?.Notes,
            Unsaved(Priority, _waiting?.Priority ?? Sending?.Priority ?? _saved.Priority) ?? _waiting?.Priority,
            Unsaved(DueText, _waiting?.Due ?? Sending?.Due ?? _saved.Due) ?? _waiting?.Due,
            Unsaved(LabelsText, _waiting?.Labels ?? Sending?.Labels ?? _saved.Labels) ?? _waiting?.Labels,
            Title: title ?? _waiting?.Title);
    }

    /// <summary>Takes the waiting title out of the line, or null. It goes by itself, so a refused one never holds back the other fields.</summary>
    internal SetBoardCardDetailsBody? TakeTitle()
    {
        if (_waiting is not { Title: { } title } waiting)
        {
            return null;
        }

        _waiting = waiting with { Title = null };
        return Unsaved(title, Sending?.Title ?? _savedTitle) is null ? null : new(waiting.Card, Notes: null, Priority: null, Due: null, Labels: null, Title: title);
    }

    /// <summary>Takes the other waiting fields out of the line, or null when Sindri has them all.</summary>
    internal SetBoardCardDetailsBody? TakeDetails()
    {
        if (_waiting is not { } waiting)
        {
            return null;
        }

        _waiting = waiting with { Notes = null, Priority = null, Due = null, Labels = null };
        var body = new SetBoardCardDetailsBody(
            waiting.Card,
            Unsaved(waiting.Notes, Sending?.Notes ?? _saved.Notes),
            Unsaved(waiting.Priority, Sending?.Priority ?? _saved.Priority),
            Unsaved(waiting.Due, Sending?.Due ?? _saved.Due),
            Unsaved(waiting.Labels, Sending?.Labels ?? _saved.Labels));
        return body is { Notes: null, Priority: null, Due: null, Labels: null } ? null : body;
    }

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
        IsDrawing = true;
        try
        {
            if ((_waiting?.Notes ?? Sending?.Notes) is null && string.Equals(Notes, was.Notes, StringComparison.Ordinal))
            {
                Notes = served.Notes;
            }

            if ((_waiting?.Priority ?? Sending?.Priority) is null && string.Equals(Priority, was.Priority, StringComparison.Ordinal))
            {
                Priority = served.Priority;
            }

            if ((_waiting?.Due ?? Sending?.Due) is null && string.Equals(DueText, was.Due, StringComparison.Ordinal))
            {
                DueText = served.Due;
            }

            if ((_waiting?.Labels ?? Sending?.Labels) is null && string.Equals(LabelsText, was.Labels, StringComparison.Ordinal))
            {
                LabelsText = served.Labels;
            }

            IsTitleFromIssue = string.Equals(row.Source?.Kind, "linear", StringComparison.Ordinal);
            var title = BoardText.Clean(row.Title);
            if ((_waiting?.Title ?? Sending?.Title) is null && string.Equals(TitleText, _savedTitle, StringComparison.Ordinal))
            {
                TitleText = title;
            }

            _savedTitle = title;
        }
        finally
        {
            IsDrawing = false;
        }

        NotesStateChanged();
    }

    private void NotesStateChanged()
    {
        OnChanged(nameof(HasUnsavedNotes));
        OnChanged(nameof(ShowsNotesState));
        OnChanged(nameof(NotesStateText));
    }

    private static string? Unsaved(string? typed, string saved) => string.Equals(typed, saved, StringComparison.Ordinal) ? null : typed;
}

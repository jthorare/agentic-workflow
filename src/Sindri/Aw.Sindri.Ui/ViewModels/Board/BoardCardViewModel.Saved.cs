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
    private string KnownTitle => Newest(_waiting?.Title, Sending?.Title, _savedTitle);

    /// <summary>Puts what was typed in line to be sent. A newer value of a field takes the place of the one that waits.</summary>
    internal void LineUp(string card)
    {
        var waiting = _waiting ?? Nothing(card);
        var sending = Sending ?? Nothing(card);
        var title = string.IsNullOrWhiteSpace(TitleText) ? null : TitleText;
        _waiting = new(
            card,
            InLine(Notes, waiting.Notes, sending.Notes, _saved.Notes),
            InLine(Priority, waiting.Priority, sending.Priority, _saved.Priority),
            InLine(DueText, waiting.Due, sending.Due, _saved.Due),
            InLine(LabelsText, waiting.Labels, sending.Labels, _saved.Labels),
            Title: InLine(title, waiting.Title, sending.Title, _savedTitle));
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
        var sending = Sending ?? Nothing(waiting.Card);
        var body = new SetBoardCardDetailsBody(
            waiting.Card,
            News(waiting.Notes, sending.Notes, _saved.Notes),
            News(waiting.Priority, sending.Priority, _saved.Priority),
            News(waiting.Due, sending.Due, _saved.Due),
            News(waiting.Labels, sending.Labels, _saved.Labels));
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

    // why: what is saved is set last, so a redraw that throws part way does not make the boxes it missed look typed
    private void DrawDetails(BoardCardRowView row)
    {
        var served = (Notes: row.Notes ?? string.Empty, Priority: row.Priority ?? "None", Due: row.Due ?? string.Empty, Labels: row.Labels ?? string.Empty);
        var title = BoardText.Clean(row.Title);
        IsDrawing = true;
        try
        {
            DrawBoxes(served);
            DrawTitle(row, title);
            (_saved, _savedTitle) = (served, title);
        }
        finally
        {
            IsDrawing = false;
        }

        NotesStateChanged();
    }

    private void DrawBoxes((string Notes, string Priority, string Due, string Labels) served)
    {
        var waiting = _waiting ?? Nothing(string.Empty);
        var sending = Sending ?? Nothing(string.Empty);
        Notes = Redrawn(Notes, _saved.Notes, served.Notes, waiting.Notes ?? sending.Notes);
        Priority = Redrawn(Priority, _saved.Priority, served.Priority, waiting.Priority ?? sending.Priority);
        DueText = Redrawn(DueText, _saved.Due, served.Due, waiting.Due ?? sending.Due);
        LabelsText = Redrawn(LabelsText, _saved.Labels, served.Labels, waiting.Labels ?? sending.Labels);
    }

    private void DrawTitle(BoardCardRowView row, string title)
    {
        IsTitleFromIssue = string.Equals(row.Source?.Kind, "linear", StringComparison.Ordinal);
        TitleText = Redrawn(TitleText, _savedTitle, title, _waiting?.Title ?? Sending?.Title);
    }

    // a box with unsaved typing, or whose field waits or is on its way, keeps what it holds
    private static string Redrawn(string box, string was, string served, string? pending) =>
        pending is null && string.Equals(box, was, StringComparison.Ordinal) ? served : box;

    private static SetBoardCardDetailsBody Nothing(string card) => new(card, Notes: null, Priority: null, Due: null, Labels: null);

    // the value Sindri will have
    private static string Newest(string? waiting, string? sending, string saved) => waiting ?? sending ?? saved;

    // what stays in line for a field: the typed value when it is news, else the one that waits
    private static string? InLine(string? typed, string? waiting, string? sending, string saved) => Unsaved(typed, Newest(waiting, sending, saved)) ?? waiting;

    // the waiting value, unless Sindri has it or is being sent it
    private static string? News(string? waiting, string? sending, string saved) => Unsaved(waiting, sending ?? saved);

    private void NotesStateChanged()
    {
        OnChanged(nameof(HasUnsavedNotes));
        OnChanged(nameof(ShowsNotesState));
        OnChanged(nameof(NotesStateText));
    }

    private static string? Unsaved(string? typed, string saved) => string.Equals(typed, saved, StringComparison.Ordinal) ? null : typed;
}

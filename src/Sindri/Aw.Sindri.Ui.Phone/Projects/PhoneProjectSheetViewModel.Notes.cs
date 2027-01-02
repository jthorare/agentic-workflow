using Aw.Sindri.Contracts.Projects;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Projects;

/// <content>The notes. Saving them asks for no fingerprint: the version that was read guards them, and a refused save keeps what was typed.</content>
internal sealed partial class PhoneProjectSheetViewModel
{
    private string _base = string.Empty;
    private long _version;
    private Action _after = static () => { };

    /// <summary>Gets the notes as last read, or null.</summary>
    public string? Notes { get; private set => Set(ref field, value); }

    public bool IsEditing { get; private set => Set(ref field, value); }

    /// <summary>Gets or sets the notes as typed.</summary>
    public string Draft
    {
        get;
        set
        {
            Set(ref field, value ?? string.Empty);
            OnChanged(nameof(Counter));
            OnChanged(nameof(CanSave));
        }
    } = string.Empty;

    public string Counter => Labels.ProjectNotesCounter(Draft.Length);

    /// <summary>Gets what stands on the computer now, when it changed while these notes were typed, or null.</summary>
    public string? Newer { get; private set => Set(ref field, value); }

    public string? NotesProblem { get; private set => Set(ref field, value); }

    public bool IsSaving
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(CanSave));
            OnChanged(nameof(SaveLabel));
        }
    }

    public string SaveLabel => IsSaving ? Labels.ProjectNotesSaving : "Save notes";

    public bool CanSave => !IsSaving && Draft.Length <= Labels.ProjectNotesMax;

    /// <summary>Gets a value indicating whether leaving would throw typed words away, and the person is asked.</summary>
    public bool IsAskingDiscard { get; private set => Set(ref field, value); }

    public PhoneCommand EditNotes { get; }

    public PhoneCommand SaveNotes { get; }

    public PhoneCommand CancelNotes { get; }

    public PhoneCommand Discard { get; }

    public PhoneCommand KeepEditing { get; }

    internal bool IsDirty => IsEditing && !string.Equals(Draft.Trim(), _base.Trim(), StringComparison.Ordinal);

    /// <summary>Goes on at once when nothing is typed, else after the person said that it may go.</summary>
    /// <param name="after">What comes next.</param>
    internal void Leave(Action after)
    {
        _after = after;
        if (IsDirty)
        {
            IsAskingDiscard = true;
        }
        else
        {
            Drop();
        }
    }

    private void Drop()
    {
        (IsAskingDiscard, IsEditing, Newer, NotesProblem) = (false, false, null, null);
        var after = _after;
        _after = static () => { };
        after();
    }

    private void Edit()
    {
        (_base, _version) = (_card.Notes ?? string.Empty, _card.Version);
        (Draft, Newer, NotesProblem, Said, IsEditing) = (_base, null, null, null, true);
    }

    private void ShowNotes(ProjectCardView card) => Notes = card.Notes is { Length: > 0 } notes ? UntrustedText.Block(notes) : null;

    private async Task Save()
    {
        if (!IsEditing || !CanSave)
        {
            return;
        }

        if (!IsDirty)
        {
            Leave(static () => { });
            return;
        }

        (NotesProblem, IsAskingDiscard, IsSaving) = (null, false, true);
        try
        {
            await Send(Draft.Trim()).ConfigureAwait(true);
        }
        finally
        {
            IsSaving = false;
        }
    }

    private async Task Send(string typed)
    {
        var change = new ProjectChange(_version, Notes: typed.Length == 0 ? null : typed, ClearNotes: typed.Length == 0);
        var saved = await _context.Api.ChangeProject(_context.Address(), Id, change, CancellationToken.None).ConfigureAwait(true);
        if (!saved.IsError)
        {
            await Kept().ConfigureAwait(true);
        }
        else if (string.Equals(saved.Error.Code, Conflict, StringComparison.Ordinal))
        {
            await Compare(typed).ConfigureAwait(true);
        }
        else
        {
            NotesProblem = "Not saved. Your text is still here. " + ProjectWords.Failed(_context, saved.Error);
        }
    }

    private Task Kept()
    {
        Drop();
        Said = "Notes saved.";
        return _read(null);
    }

    // Somebody else changed the project since these notes were opened. The next save goes over what is shown here, so the person sees it first.
    private async Task Compare(string typed)
    {
        var now = await _context.Api.Project(_context.Address(), Id, CancellationToken.None).ConfigureAwait(true);
        if (now.IsError)
        {
            NotesProblem = "This project changed on the computer, and its new notes can't be read yet. Your text is still here. "
                + ProjectWords.Failed(_context, now.Error);
            return;
        }

        var there = now.Value.Project.Notes ?? string.Empty;
        if (string.Equals(there.Trim(), typed, StringComparison.Ordinal))
        {
            // why: an earlier save arrived and its answer got lost with the link
            await Kept().ConfigureAwait(true);
            return;
        }

        (_base, _version) = (there, now.Value.Project.Version);
        Newer = there.Length == 0 ? "The notes are empty there now." : UntrustedText.Block(there);
        NotesProblem = "This project changed on the computer since you opened it. Save again to replace its notes with yours.";
    }
}

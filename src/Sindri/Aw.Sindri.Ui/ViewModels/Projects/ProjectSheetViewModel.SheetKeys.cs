namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>The project sheet's keyboard shortcuts and discard confirmation (#2967, <see cref="ProjectSheetViewModel"/> continued).</summary>
internal sealed partial class ProjectSheetViewModel
{
    /// <summary>Unsaved edits asked "Discard changes?": focus goes to Keep editing.</summary>
    internal event EventHandler? KeepEditingFocusRequested;

    /// <summary>Keep editing closed the question: focus goes back to the edit form.</summary>
    internal event EventHandler? EditFormFocusRequested;

    /// <summary>S pressed on the sheet: focus goes to the state chips.</summary>
    internal event EventHandler? StateFocusRequested;

    /// <summary>Discard was pressed: the shell closes the sheet.</summary>
    internal event EventHandler? LeaveConfirmed;

    /// <summary>True while "Discard changes?" is asking.</summary>
    public bool IsConfirmingDiscard { get; private set => Set(ref field, value); }

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>"Discard changes?"</summary>
    public string DiscardQuestion => Labels.ProjectDiscardQuestion;

    /// <summary>"Keep editing".</summary>
    public string KeepEditingText => Labels.ProjectKeepEditing;

    /// <summary>"Discard".</summary>
    public string DiscardText => Labels.ProjectDiscard;
#pragma warning restore CA1822, MA0041

    /// <summary>The sheet is about to close: asks "Discard changes?" when edits are unsaved.</summary>
    internal bool Leaving()
    {
        if (!HasUnsavedEdits)
        {
            return false;
        }

        IsConfirmingDiscard = true;
        KeepEditingFocusRequested?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private bool EscapeDiscard()
    {
        if (!IsConfirmingDiscard)
        {
            return Leaving();
        }

        KeepEditing();
        return true;
    }

    /// <summary>Closes the discard question and returns focus to the edit form.</summary>
    internal void KeepEditing()
    {
        if (!IsConfirmingDiscard)
        {
            return;
        }

        IsConfirmingDiscard = false;
        EditFormFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Drops unsaved edits and lets the sheet close.</summary>
    internal void Discard()
    {
        if (!IsConfirmingDiscard || IsSaving)
        {
            return;
        }

        IsConfirmingDiscard = false;
        if (IsEditing)
        {
            CancelEdit();
        }

        if (NotesCard is { IsEditing: true } notes)
        {
            notes.CancelEdit();
        }

        LeaveConfirmed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>One single key while the sheet has focus and no text box does: S state, H hide, O or Shift+O open link, Delete or Back remove.</summary>
    internal bool PressSheetKey(string key, CancellationToken cancellationToken) =>
        IsShown && !IsConfirmingRemove && !IsConfirmingDiscard && DispatchSheetKey(key, cancellationToken);

    private bool DispatchSheetKey(string key, CancellationToken cancellationToken) =>
        string.Equals(key, "S", StringComparison.Ordinal) ? RunState()
        : string.Equals(key, "H", StringComparison.Ordinal) ? RunHide(cancellationToken)
        : IsOpenKey(key) ? RunOpenLink(cancellationToken)
        : ProjectsPageViewModel.IsRemoveKey(key) && RunRemove();

    private static bool IsOpenKey(string key) => string.Equals(key, "O", StringComparison.Ordinal) || string.Equals(key, "Shift+O", StringComparison.Ordinal);

    private bool RunState() => Run(CanSetState && !IsSaving, () => StateFocusRequested?.Invoke(this, EventArgs.Empty));

    private bool RunHide(CancellationToken cancellationToken) => Run(CanHide && !IsEditing && !IsSaving, () => _ = Hide(cancellationToken));

    private bool RunOpenLink(CancellationToken cancellationToken) =>
        Links.FirstOrDefault(static l => l.CanOpen) is { } link && Run(when: true, () => _ = link.Open(cancellationToken));

    private bool RunRemove() => Run(CanRemove && !IsEditing && !IsSaving, AskRemove);

    private static bool Run(bool when, Action act)
    {
        if (!when)
        {
            return false;
        }

        act();
        return true;
    }
}

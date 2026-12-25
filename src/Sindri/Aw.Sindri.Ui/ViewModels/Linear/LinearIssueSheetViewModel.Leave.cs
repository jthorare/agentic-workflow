
namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>The question before unsaved edits go: Esc, Back or another issue (<see cref="LinearIssueSheetViewModel"/>, continued).</summary>
internal sealed partial class LinearIssueSheetViewModel : ITypedSheet
{
    /// <summary>Esc or Back: the discard question answers its safe choice; unsaved edits ask first.</summary>
    /// <returns>True when the key was spent on the question; false when nothing is unsaved and the sheet may close.</returns>
    internal bool Escape()
    {
        if (IsConfirmingDiscard)
        {
            KeepEditing();
            return true;
        }

        return Leaving();
    }

    /// <summary>The sheet is about to close or be replaced: asks when edits are unsaved.</summary>
    /// <param name="then">What to do once Discard is pressed (the shell's own way on, such as following a link or Back); when null, <see cref="LeaveConfirmed"/> is raised and the shell closes the sheet.</param>
    /// <returns>True when the question is showing and the sheet must wait for the answer.</returns>
    internal bool Leaving(Action? then = null)
    {
        if (!HasUnsaved)
        {
            return false;
        }

        _then = then;
        IsConfirmingDiscard = true;
        OnChanged(nameof(DiscardBody));
        FocusRequested?.Invoke(this, new ValueEventArgs<LinearIssueFocus>(LinearIssueFocus.KeepEditing));
        return true;
    }

    /// <summary>Goes back to the form from the discard question.</summary>
    internal void KeepEditing()
    {
        if (!IsConfirmingDiscard)
        {
            return;
        }

        (IsConfirmingDiscard, _then) = (false, null);
        FocusRequested?.Invoke(this, new ValueEventArgs<LinearIssueFocus>(LinearIssueFocus.Form));
    }

    /// <summary>True when Discard works: no save, comment or reply is out.</summary>
    public bool CanDiscard => !IsSaving && !IsPosting && !Threads.IsPosting;

    /// <summary>Drops the edits and lets the leaving go ahead.</summary>
    internal void Discard()
    {
        if (!IsConfirmingDiscard || !CanDiscard)
        {
            return;   // no question, or a write is out: its answer decides what is left to drop (an unknown outcome can still be dropped)
        }

        // Taken before the revert: putting the last field back settles the question, which drops the pending way on.
        var then = _then;
        _then = null;
        foreach (var field in Editable)
        {
            field.Revert();
        }

        ClearComment();
        (ConflictRows, HasConflict, IsConfirmingDiscard) = ([], false, false);
        if (then is not null)
        {
            then();
        }
        else
        {
            LeaveConfirmed?.Invoke(this, EventArgs.Empty);
        }
    }

    // Nothing is left to lose (a save applied, or the edits were put back): the question and its pending way on go.
    private void SettleQuestion()
    {
        if (!HasUnsaved)
        {
            (IsConfirmingDiscard, _then) = (false, null);
        }
    }

    bool ITypedSheet.HoldsTypedText => HasUnsaved;

    void ITypedSheet.AskToDiscard() => _ = Leaving();
}

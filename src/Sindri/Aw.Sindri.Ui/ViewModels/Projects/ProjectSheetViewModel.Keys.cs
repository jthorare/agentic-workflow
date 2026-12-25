namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>Pending row-triggered actions on the project sheet (<see cref="ProjectSheetViewModel"/>, continued; #2962).</summary>
internal sealed partial class ProjectSheetViewModel
{
    private int _pendingAction;   // 0 none, 1 edit notes, 2 ask remove

    internal event EventHandler? NotesFocusRequested;

    internal void ClearPendingAction() => _pendingAction = 0;

    internal void RequestEditNotesOnShow() { if (IsProblem) { return; } _pendingAction = 1; if (IsShown) { ApplyPendingAction(); } }

    internal void RequestRemoveOnShow() { if (IsProblem) { return; } _pendingAction = 2; if (IsShown) { ApplyPendingAction(); } }

    private void ApplyPendingAction()
    {
        var action = _pendingAction;
        _pendingAction = 0;
        if (action == 1)
        {
            EditNotesPressed();
            NotesFocusRequested?.Invoke(this, EventArgs.Empty);
        }
        else if (action == 2)
        {
            AskRemove();
        }
    }
}

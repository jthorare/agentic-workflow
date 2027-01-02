using System.Diagnostics.CodeAnalysis;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Toast;
using Aw.Sindri.Ui.ViewModels.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>
/// The Workflows page in the shell (<see cref="ShellViewModel"/>, continued; #2258 PR 17 part 1): it reads when it becomes the page shown (and once on connect when it
/// was shown before Sindri answered), returns to its list when left, and while shown reads again (the list and the level open) after a 'workflow.run.*' or 'workflow.node.*' event or a change of a workflow (created, revised, activated, paused, archived),
/// at the follower's pace (one re-read per 250 ms burst). A tab after Projects; G W and the palette open it too.
/// </summary>
internal sealed partial class ShellViewModel
{
    /// <summary>The Workflows page's view model.</summary>
    public WorkflowsPageViewModel Workflows { get; private set; }

    /// <summary>True on Workflows.</summary>
    public bool IsWorkflows => CurrentPage == PageId.Workflows;

    // What the workflow Undo toast asks before it runs: the button repaints when any of it changes, not at the toast's next tick.
    private static readonly string[] _undoInputs = [nameof(OpsEditor.BaseRevision), nameof(OpsEditor.IsSending), nameof(OpsEditor.NeedsReload), nameof(OpsEditor.Slug), nameof(WorkflowsPageViewModel.IsChangingState)];

    private void RefreshToastUndo(string? property)
    {
        if (property is not null && _undoInputs.Contains(property, StringComparer.Ordinal))
        {
            Toast.RefreshUndo();
        }
    }

    // A run's link (a Needs-you row's "Open the run", the tray, a second launch): entering the page reads it, and that read goes to the linked run. The page
    // already shown is not entered again, so it is read here. With no Sindri yet the page keeps the run and opens it on the first read after connect.
    private void OpenWorkflowRun(string run)
    {
        var shown = IsWorkflows;
        Workflows.LinkTo(run);
        GoTo(PageId.Workflows);
        if (shown && Health.ApiUrl() is { } url)
        {
            _ = Workflows.Show(url, CancellationToken.None);
        }
    }

    /// <summary>The window came forward or went away: the run page marks a run that ended meanwhile once it is in front.</summary>
    /// <param name="inFront">True while the window is shown, not minimised and active.</param>
    internal void SetWindowInFront(bool inFront) => _ = Workflows.Run.SetInFront(inFront);

    [MemberNotNull(nameof(Workflows))]
    private void InitWorkflows(IClipboard clipboard, WindowPorts ports)
    {
        Workflows = new WorkflowsPageViewModel(_api, _clock, clipboard) { Evolution = ports };
        Workflows.StepSaved += (_, saved) => ShowToast(new ToastMessage(Labels.WfStepSavedToast, saved.Undo, UndoAllowed: saved.CanUndo));   // "Step saved. Undo (Ctrl+Z)"
        Workflows.Editor.PropertyChanged += (_, e) => RefreshToastUndo(e.PropertyName);   // a canvas edit moves the editor's revision; a send or a reload holds Undo off meanwhile
        Workflows.PropertyChanged += (_, e) => RefreshToastUndo(e.PropertyName);   // an Activate or Pause on the way
        Health.Banner.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(ViewsBanner.IsStalled), StringComparison.Ordinal) || string.Equals(e.PropertyName, nameof(ViewsBanner.Rebuild), StringComparison.Ordinal))
            {
                Workflows.SetViewsStalled(Health.Banner.IsStalled, Health.Banner.Rebuild);   // the list level says "can't load" with the same Rebuild action as the banner
            }
        };
        Workflows.SetViewsStalled(Health.Banner.IsStalled, Health.Banner.Rebuild);
        Health.OnTick(Workflows.Age);
        Health.Follow(FollowWorkflows);
        PropertyChanged += (_, e) =>
        {
            if (!string.Equals(e.PropertyName, nameof(IsWorkflows), StringComparison.Ordinal))
            {
                return;
            }

            if (!IsWorkflows)
            {
                Workflows.Leave();
            }
            else if (Health.ApiUrl() is { } url)
            {
                _ = Workflows.Show(url, CancellationToken.None);
            }
        };
    }

    private long _workflowEventsSeen;
    private int _workflowsConnection;

    // Shown before connect: its first read, or the run a link asked for. A run or a workflow moved, or Sindri is back: read again.
    // An event counts as seen once its read has ended: a read the follow's end cancelled is made again after the reconnect, and a list read that failed on the next round.
    private async Task FollowWorkflows(Uri url, CancellationToken cancellationToken)
    {
        var (heard, connection) = (Health.WorkflowEvents, Health.ConnectionEpoch);
        var moved = heard != _workflowEventsSeen || connection != _workflowsConnection;
        if (IsWorkflows && (moved || Workflows.IsReading || Workflows.HasLinkedRun || (Workflows.IsList && (Workflows.IsFailed || Workflows.IsUnreadable))))
        {
            await Workflows.Show(url, cancellationToken).ConfigureAwait(true);
        }

        (_workflowEventsSeen, _workflowsConnection) = (heard, connection);
    }
}

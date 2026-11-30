using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>
/// The Workflows page (<see cref="WorkflowsPageViewModel"/>, continued): Delete, the last item of the header's ⋯ menu (Workflows page spec §4.9, #3306). It always opens one confirm
/// with three forms: off (Delete, red), active (Pause, then the first form in place) and a run going (Open the run, Cancel the run). The call is sent once; after it the list is read again and
/// a notice names what was kept and freed; the page returns to the list only when it still shows that workflow. The server decides: a 114 or 115 answer turns the confirm into that form.
/// </summary>
internal sealed partial class WorkflowsPageViewModel
{
    private const string DeleteActiveCode = "SND-GRAPH-114";
    private const string DeleteInFlightCode = "SND-GRAPH-115";
    private const string DeleteNotFoundCode = "SND-GRAPH-008";
    private const string DeleteArchivedCode = "SND-GRAPH-011";

    private enum DeleteForm
    {
        Closed,
        Off,
        Active,
        InFlight,
    }

    private DeleteForm _deleteForm = DeleteForm.Closed;

    /// <summary>True when a workflow's runs are shown: the ⋯ menu offers Delete.</summary>
    public bool CanDelete => IsRuns && OpenRow is not null;

    /// <summary>True while the confirm is open.</summary>
    public bool IsConfirmingDelete => _deleteForm != DeleteForm.Closed;

    /// <summary>True for the off form: Cancel and a red Delete.</summary>
    public bool IsDeleteOffForm => _deleteForm == DeleteForm.Off;

    /// <summary>True for the active form: Cancel and Pause.</summary>
    public bool IsDeleteActiveForm => _deleteForm == DeleteForm.Active;

    /// <summary>True for the in-flight form: Close, Open the run and Cancel the run.</summary>
    public bool IsDeleteInFlightForm => _deleteForm == DeleteForm.InFlight;

    /// <summary>The confirm's sentence for its form, naming the workflow.</summary>
    public string DeleteConfirmText => _deleteForm switch
    {
        DeleteForm.Off => Labels.WfDeleteConfirm(Runs.Title),
        DeleteForm.Active => Labels.WfDeleteActive(Runs.Title),
        DeleteForm.InFlight => Labels.WfDeleteInFlight(Runs.Title, _deletePausedHere && OpenRow is { IsActive: false }),   // off now only while the row says so (#4659)
        DeleteForm.Closed => string.Empty,
        _ => string.Empty,
    };

    /// <summary>The red button's words: "Delete", or "Deleting…" while its call is on the way.</summary>
    public string DeleteYesText => IsDeleting ? Labels.WfDeleteBusy : Labels.WfDeleteYes;

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>The ⋯ menu item's words.</summary>
    public string DeleteMenuText => Labels.WfDelete;

    /// <summary>The off form's footer naming its keys.</summary>
    public string DeleteKeysText => Labels.WfDeleteKeys;

    /// <summary>The ⋯ button's accessible name.</summary>
    public string MoreText => Labels.WfMore;

    /// <summary>The confirm's Cancel; "Close" in the run form, whose other button is Cancel the run (#4659).</summary>
    public string DeleteCancelText => IsDeleteInFlightForm ? Labels.WfDeleteClose : Labels.WfDeleteCancel;

    /// <summary>The active form's Pause.</summary>
    public string DeletePauseText => IsChangingState ? Labels.WfPauseBusy : Labels.WfDeletePause;

    /// <summary>The in-flight form's Open the run.</summary>
    public string DeleteOpenRunText => Labels.WfDeleteOpenRun;

    /// <summary>The notice's close button's accessible name.</summary>
    public string DeletedDismissText => Labels.WfDeletedDismiss;
#pragma warning restore CA1822, MA0041

    /// <summary>True when the red button can be pressed: no delete is on the way, and no run whose cancel was sent is still going.</summary>
    public bool CanConfirmDelete => IsDeleteOffForm && !IsDeleting && !IsWaitingForDeleteRun;

    /// <summary>What the confirm says when Delete was refused for another reason or got no answer; empty otherwise.</summary>
    public string DeleteNoteText { get; private set { Set(ref field, value); OnChanged(nameof(HasDeleteNote)); } } = string.Empty;

    /// <summary>True when the confirm holds a refusal.</summary>
    public bool HasDeleteNote => DeleteNoteText.Length > 0;

    /// <summary>
    /// The list's notice after a delete: "Deleted Nightly size check. Its 12 runs are kept. 1.2 MB freed.", leaving out the parts that are zero, and the resources that stayed. No Undo.
    /// A delete that was refused or got no answer after its confirm was left says so here too: "Couldn't delete Nightly size check. …" (#4682).
    /// It stays until its close button is pressed or a workflow opens. A slow delete sets it while another workflow is open: it then waits for the list.
    /// Two deletes on the way at once each add their line: none overwrites the other, and a line about resources that stayed is first (#4659).
    /// </summary>
    public string DeletedNoticeText { get; private set { Set(ref field, value); OnChanged(nameof(HasDeletedNotice)); } } = string.Empty;

    /// <summary>True when the list shows the notice.</summary>
    public bool HasDeletedNotice => DeletedNoticeText.Length > 0;

    /// <summary>True when the notice says some resources stayed, or that a delete did not go through: it shows in the attention tint.</summary>
    public bool DeletedNoticeNeedsAction { get; private set => Set(ref field, value); }

    /// <summary>The run the in-flight form opens, from the 115 answer's runId member; empty otherwise.</summary>
    public string DeleteRunId { get; private set; } = string.Empty;

    /// <summary>
    /// True when the form shows Open the run: the run form, and the Delete form while it waits for a cancelled run to end. A run that never ends holds Delete, so the
    /// form that says "waiting" gives the way to that run (#4682).
    /// </summary>
    public bool ShowsDeleteOpenRun => IsDeleteInFlightForm || (IsDeleteOffForm && IsWaitingForDeleteRun);

    /// <summary>True when Open the run can be pressed: the 115 answer named the run, or the form waits for a run. When the 115 named none, the button is off and the note says why.</summary>
    public bool CanOpenDeleteRun => DeleteRunToOpen.Length > 0;

    // the run Open the run opens: the one the 115 answer named in the run form, the awaited one in the Delete form that waits; empty otherwise
    private string DeleteRunToOpen => IsDeleteInFlightForm ? DeleteRunId : IsDeleteOffForm && _awaitedRuns.TryGetValue(Runs.Slug, out var awaited) ? awaited : string.Empty;

    /// <summary>Opens the confirm in the form the open workflow's row says (active or off). Sends nothing.</summary>
    internal void RequestDelete()
    {
        if (!CanDelete)
        {
            return;
        }

        DeleteNoteText = string.Empty;
        SetDeleteForm(OpenRow is { IsActive: true } ? DeleteForm.Active : DeleteForm.Off);
    }

    /// <summary>Closes the confirm (Cancel or Close, Esc). Nothing is deleted.</summary>
    internal void CancelDelete()
    {
        if (!CanCloseDelete)
        {
            return;   // the delete or the run's cancel is on the way: its answer moves the confirm, and says what came of it
        }

        DeleteNoteText = string.Empty;
        SetDeleteForm(DeleteForm.Closed);
    }

    /// <summary>
    /// The red Delete (or Ctrl+Enter) in the off form: sends the delete once. A success returns to the list, reads it again and shows the notice; a 114 or 115 turns the confirm
    /// into that form; any other refusal is said in the confirm.
    /// </summary>
    /// <param name="cancellationToken">Cancels the call and the read.</param>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal async Task ConfirmDelete(CancellationToken cancellationToken)
    {
        if (_url is not { } url || !CanConfirmDelete || Runs.Slug.Length == 0)
        {
            return;
        }

        var slug = Runs.Slug;
        var name = Runs.Title.Length > 0 ? Runs.Title : slug;   // the notice names the workflow as the confirm did
        DeleteNoteText = string.Empty;
        ShowDeleteRunNews();
        SetDeleting(slug, deleting: true);
        try
        {
            var deleted = await Api.DeleteWorkflow(url, slug, cancellationToken).ConfigureAwait(true);
            if (deleted.IsError)
            {
                var here = string.Equals(Runs.Slug, slug, StringComparison.Ordinal) && IsConfirmingDelete;   // a refusal is said in its confirm only where that still is; else in the list's notice (#4682)
                await (here ? DeleteRefused(url, deleted.Error, cancellationToken) : DeleteRefusedAway(url, name, deleted.Error, cancellationToken)).ConfigureAwait(true);
                return;
            }

            await DeleteLanded(url, slug, name, deleted.Value, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            SetDeleting(slug, deleting: false);
        }
    }

    // a success always lands: the workflow is gone whatever the page shows now, so the list is read again and the notice is set. The page moves to the list only
    // when it still shows that workflow: a slow delete of A must not pull the person off B, which they opened meanwhile (#4545)
    private async Task DeleteLanded(Uri url, string slug, string name, WorkflowArchived gone, CancellationToken cancellationToken)
    {
        if (string.Equals(Runs.Slug, slug, StringComparison.Ordinal))
        {
            SetDeleteForm(DeleteForm.Closed);
            SetLevel(Level.List);
        }

        AddDeletedNotice(Labels.WfDeleted(name, gone.RunsKept, gone.BytesFreed, gone.ResourcesStayed), gone.ResourcesStayed.Count > 0);
        await ReadList(url, cancellationToken).ConfigureAwait(true);
    }

    /// <summary>The notice's close button: the notice goes. Nothing else changes.</summary>
    internal void DismissDeletedNotice()
    {
        DeletedNoticeText = string.Empty;
        DeletedNoticeNeedsAction = false;
    }

    /// <summary>Open the run, in the run form and in the Delete form that waits for a cancelled run: closes the confirm and opens the run that is still going.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that completes when the run is shown.</returns>
    internal Task OpenDeleteRun(CancellationToken cancellationToken)
    {
        if (!CanOpenDeleteRun)
        {
            return Task.CompletedTask;
        }

        var run = DeleteRunToOpen;
        SetDeleteForm(DeleteForm.Closed);
        return OpenRun(run, cancellationToken);
    }

    // 008 or 011: the workflow is already gone, so the list is read again; 114: the workflow is active after all (the list was stale), so the list is read again and the Pause form shows; 115: the run form, naming the run;
    // anything else is said in the confirm, and no answer from Sindri reads the list again (the delete may have applied).
    private async Task DeleteRefused(Uri url, Error error, CancellationToken cancellationToken)
    {
        if (string.Equals(error.Code, DeleteActiveCode, StringComparison.Ordinal))
        {
            SetDeleteForm(DeleteForm.Active);
            _deleteSaidActive = true;   // Sindri's word, not the row's: Pause reads the row again when it is behind
            await ReadList(url, cancellationToken).ConfigureAwait(true);
            return;
        }

        if (string.Equals(error.Code, DeleteNotFoundCode, StringComparison.Ordinal) || string.Equals(error.Code, DeleteArchivedCode, StringComparison.Ordinal))
        {
            SetDeleteForm(DeleteForm.Closed);   // already gone (deleted from the CLI or another window): the list says so
            SetLevel(Level.List);
            await ReadList(url, cancellationToken).ConfigureAwait(true);
            return;
        }

        if (string.Equals(error.Code, DeleteInFlightCode, StringComparison.Ordinal))
        {
            DeleteRunId = RunIdIn(error);
            SetDeleteForm(DeleteForm.InFlight);
            DeleteNoteText = DeleteRunId.Length == 0 ? Labels.WfDeleteNoRunId : string.Empty;
            return;
        }

        DeleteNoteText = string.Equals(error.Code, SindriUiErrors.Unreachable.Code, StringComparison.Ordinal) ? Labels.WfStateUnsure(error) : Labels.WfDeleteRefused(error);
        if (string.Equals(error.Code, SindriUiErrors.Unreachable.Code, StringComparison.Ordinal))
        {
            await ReadList(url, cancellationToken).ConfigureAwait(true);
        }
    }

    // the 115 answer names the run in its runId member (#4545); the message's words are never read for it
    private static string RunIdIn(Error error) =>
        error.Extensions?.Where(static m => string.Equals(m.Key, "runId", StringComparison.Ordinal) && m.Value.ValueKind == JsonValueKind.String).Select(static m => m.Value.GetString()).FirstOrDefault() ?? string.Empty;

    private void SetDeleteForm(DeleteForm form)
    {
        if (form != DeleteForm.InFlight)
        {
            DeleteRunId = string.Empty;
        }

        _deleteForm = form;
        ShowDeleteRunNews();
        _deleteSaidActive = false;
        _deletePausedHere &= form is DeleteForm.Off or DeleteForm.InFlight;   // a closed confirm, or one that must pause again, paused nothing yet
        OnChanged(nameof(IsConfirmingDelete));
        OnChanged(nameof(IsDeleteOffForm));
        OnChanged(nameof(IsDeleteActiveForm));
        OnChanged(nameof(IsDeleteInFlightForm));
        OnChanged(nameof(DeleteConfirmText));
        OnChanged(nameof(DeleteCancelText));
        NotifyDeleting();   // the confirm may be another workflow's now
        OnChanged(nameof(DeleteRunId));
        NotifyDeleteRun();
    }

    // another workflow was opened or the level moved: the confirm was about the old one. The list's notice goes only when the list is left with it read or a workflow
    // opens (noticeToo). A move TO the list keeps it: a slow delete sets it while another workflow is open, and the list is where it is read (#4545)
    private void ForgetDelete(bool noticeToo)
    {
        DeleteNoteText = string.Empty;
        if (noticeToo)
        {
            DismissDeletedNotice();
        }

        SetDeleteForm(DeleteForm.Closed);
        OnChanged(nameof(CanDelete));
    }
}

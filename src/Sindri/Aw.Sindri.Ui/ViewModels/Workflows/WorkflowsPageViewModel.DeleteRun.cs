using Aw.Kernel;
using Aw.Sindri.Contracts.Workflows;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>
/// The Workflows page (<see cref="WorkflowsPageViewModel"/>, continued): Cancel the run in the Delete confirm's in-flight form (#4593, #4659). Sindri's 115 answer offers
/// "or cancel the run", so the form cancels the run it names, through the call the run page's Cancel run sends. An accepted cancel is not an ended run: the Delete form
/// comes back with Delete off and waits; each read of the workflow's runs (the page reads them again when the event stream says a run moved) looks for the run's end.
/// </summary>
internal sealed partial class WorkflowsPageViewModel
{
    // per workflow, the run whose cancel was accepted and that was not yet seen ended: that workflow's Delete is held, whatever the page shows meanwhile
    private readonly Dictionary<string, string> _awaitedRuns = new(StringComparer.Ordinal);

    // the runs whose cancel call is on the way. One run's "Cancelling…" is never another workflow's (#4659)
    private readonly HashSet<string> _cancellingRuns = new(StringComparer.Ordinal);

    /// <summary>True while the cancel of the run this form names is on the way: the button shows "Cancelling…" and is off, and a second press does nothing.</summary>
    public bool IsCancellingDeleteRun => _cancellingRuns.Contains(DeleteRunId);

    /// <summary>True when the confirm can be closed (Cancel or Close, Esc): not while its delete or its run's cancel is on the way, whose answer the form is there to show (#4659).</summary>
    public bool CanCloseDelete => !IsDeleting && !IsCancellingDeleteRun;

    /// <summary>The in-flight form's Cancel the run.</summary>
    public string DeleteCancelRunText => IsCancellingDeleteRun ? Labels.WfCancelRunBusy : Labels.WfDeleteCancelRun;

    /// <summary>True when Cancel the run can be pressed: the 115 answer named the run and no cancel is on the way. Without a run id it is off, as Open the run is, and the note says why.</summary>
    public bool CanCancelDeleteRun => IsDeleteInFlightForm && DeleteRunId.Length > 0 && !IsCancellingDeleteRun;

    /// <summary>True while the open workflow has a run whose cancel was accepted and that has not ended: Delete is off, so a press can't get the 115 again and send a second cancel.</summary>
    public bool IsWaitingForDeleteRun => _awaitedRuns.ContainsKey(Runs.Slug);

    /// <summary>
    /// True when the form shows Open the run: the run form, and the Delete form while it waits for a cancelled run to end. A run that never ends holds Delete, so the
    /// form that says "waiting" gives the way to that run (#4682).
    /// </summary>
    public bool ShowsDeleteOpenRun => IsDeleteInFlightForm || (IsDeleteOffForm && IsWaitingForDeleteRun);

    /// <summary>True when Open the run can be pressed: the 115 answer named the run, or the form waits for a run. When the 115 named none, the button is off and the note says why.</summary>
    public bool CanOpenDeleteRun => DeleteRunToOpen.Length > 0;

    // the run Open the run opens: the one the 115 answer named in the run form, the awaited one in the Delete form that waits; empty otherwise
    private string DeleteRunToOpen => IsDeleteInFlightForm ? DeleteRunId : IsDeleteOffForm && _awaitedRuns.TryGetValue(Runs.Slug, out var awaited) ? awaited : string.Empty;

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

    /// <summary>What the Delete form says after Cancel the run: waiting for the run to end, then how it ended; empty otherwise. Not a refusal, so it is not in the refusal's red.</summary>
    public string DeleteRunNewsText { get; private set { Set(ref field, value); OnChanged(nameof(HasDeleteRunNews)); } } = string.Empty;

    /// <summary>True when the Delete form holds the cancel's news.</summary>
    public bool HasDeleteRunNews => DeleteRunNewsText.Length > 0;

    /// <summary>
    /// The in-flight form's Cancel the run: asks the run the 115 answer named to stop. Sent once. A delivered cancel shows the Delete form again with Delete off until the run
    /// has ended; a run that had already ended shows it with Delete on. The owner still presses Delete. Any other refusal is said in the form, which stays.
    /// </summary>
    /// <param name="cancellationToken">Cancels the call and the read.</param>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal async Task CancelDeleteRun(CancellationToken cancellationToken)
    {
        if (_url is not { } url || !CanCancelDeleteRun)
        {
            return;
        }

        var (slug, run) = (Runs.Slug, DeleteRunId);
        DeleteNoteText = string.Empty;
        SetCancellingRun(run, cancelling: true);
        try
        {
            var cancelled = await Api.CancelWorkflowRun(url, run, cancellationToken).ConfigureAwait(true);
            await LandRunCancel(url, slug, run, cancelled, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            SetCancellingRun(run, cancelling: false);
        }
    }

    private void SetCancellingRun(string run, bool cancelling)
    {
        _ = cancelling ? _cancellingRuns.Add(run) : _cancellingRuns.Remove(run);
        NotifyDeleteRun();
    }

    // the form names another run, a cancel started or ended, or a run is awaited or no longer: the form's run buttons and the confirm's close follow
    private void NotifyDeleteRun()
    {
        OnChanged(nameof(ShowsDeleteOpenRun));
        OnChanged(nameof(CanOpenDeleteRun));
        OnChanged(nameof(IsCancellingDeleteRun));
        OnChanged(nameof(DeleteCancelRunText));
        OnChanged(nameof(CanCancelDeleteRun));
        OnChanged(nameof(CanCloseDelete));
    }

    private async Task LandRunCancel(Uri url, string slug, string run, Result<WorkflowRunCancelled> cancelled, CancellationToken cancellationToken)
    {
        var here = IsRunFormOf(slug, run);
        var ended = cancelled.IsError && Is(cancelled.Error, RunAlreadyEnded);
        if (cancelled.IsError && !ended)
        {
            if (here)   // a refusal is said only where its form still is
            {
                DeleteNoteText = RunCancelFailed(cancelled.Error);
            }

            return;
        }

        if (!ended)
        {
            AwaitRun(slug, run);   // the cancel went out whatever the page shows now: that workflow's Delete waits for the run
        }

        if (here)
        {
            SetDeleteForm(DeleteForm.Off);   // its line says "waiting" while the run is awaited
            DeleteRunNewsText = ended ? Labels.WfCancelEnded : DeleteRunNewsText;
        }

        if (!ended && ShowsRunsOf(slug))
        {
            // the run may have stopped already. Also when the answer landed after the run form was left and that workflow's runs are shown again (#4682)
            await ReadRuns(url, slug, Runs.Title, cancellationToken).ConfigureAwait(true);
        }
    }

    private bool ShowsRunsOf(string slug) => IsRuns && string.Equals(Runs.Slug, slug, StringComparison.Ordinal);

    // true while the page shows that workflow's run form, naming that run: the form the cancel was pressed in
    private bool IsRunFormOf(string slug, string run) =>
        string.Equals(Runs.Slug, slug, StringComparison.Ordinal) && IsDeleteInFlightForm && string.Equals(DeleteRunId, run, StringComparison.Ordinal);

    // That workflow's Delete waits for the run from now on. The answer can land after its run form was left and the workflow's Delete form was opened again:
    // that form is told at once, so Delete is drawn off and the line says "waiting", and does not look on and do nothing until the next runs read (#4682).
    private void AwaitRun(string slug, string run)
    {
        _awaitedRuns[slug] = run;
        if (string.Equals(Runs.Slug, slug, StringComparison.Ordinal))
        {
            ShowDeleteRunNews();
            NotifyDeleting();
            NotifyDeleteRun();   // the waiting form's Open the run
        }
    }

    // no answer at all is not a refusal: the cancel may have gone out, so the note says to check the run (#4659)
    private static string RunCancelFailed(Error error) =>
        string.Equals(error.Code, SindriUiErrors.Unreachable.Code, StringComparison.Ordinal) ? Labels.WfDeleteCancelUnsure(error) : Labels.WfCancelRefused(error);

    // Every read of the open workflow's runs that the page makes goes through here, so a run whose cancel was sent is seen when it has ended. The one read that does
    // not is the graph editor's own after a graph edit (GraphEditViewModel.ReadPage, which holds the runs and not the page): the page's next read sees the run.
    private async Task ReadRuns(Uri url, string slug, string name, CancellationToken cancellationToken)
    {
        await Runs.Read(url, slug, name, cancellationToken).ConfigureAwait(true);
        await SeeAwaitedRun(url, slug, cancellationToken).ConfigureAwait(true);
    }

    // The runs were read: when the awaited run is no longer going, Delete is on again and the line says how the run ended. A read still on the way or one that failed
    // says nothing about the run. The run is looked for among every run read, not the table's rows: a status or date filter hides rows, not what Sindri served (#4682).
    // A run on an older page (Show older runs) keeps the status it was loaded with, because only the newest page is read again: that run is read by id (#4689).
    // A run that was not read (it is on an older page that is not shown) or that can't be read by id can't be watched, so Delete is on and the line says to check it.
    private async Task SeeAwaitedRun(Uri url, string slug, CancellationToken cancellationToken)
    {
        if (AwaitedHere(slug) is not { } run)
        {
            return;
        }

        var status = Runs.Served(run)?.Status;
        var unread = false;   // true when the run is loaded but its read by id failed: told apart from a run that is not loaded (#4731)
        if (status is not null && RunStatus.IsLive(status) && Runs.IsOnOlderPage(run))
        {
            (status, unread) = await ReadAwaitedRun(url, run, cancellationToken).ConfigureAwait(true);
            if (!string.Equals(AwaitedHere(slug), run, StringComparison.Ordinal))
            {
                return;   // another workflow was opened meanwhile, or a newer read already saw this run end: this answer says nothing here
            }
        }

        if (status is null || !RunStatus.IsLive(status))
        {
            EndAwaitedRun(slug, status, unread);
        }
    }

    // The awaited run is no longer going (status set) or can't be watched (null): the wait ends, Delete is on again and the line says which.
    // A null status is a run that is not loaded (WfDeleteRunUnseen) or a loaded run whose read by id failed (unread, WfDeleteRunUnread).
    private void EndAwaitedRun(string slug, string? status, bool unread)
    {
        _ = _awaitedRuns.Remove(slug);
        if (IsDeleteOffForm)
        {
            DeleteRunNewsText = status is null ? UnwatchedLine(unread) : Labels.WfDeleteRunEnded(status);
        }

        NotifyDeleting();
        NotifyDeleteRun();   // Open the run leaves the Delete form with the wait
    }

    private static string UnwatchedLine(bool unread) => unread ? Labels.WfDeleteRunUnread : Labels.WfDeleteRunUnseen;

    // the run that workflow's Delete waits for, when the page shows that workflow's runs as read; null otherwise
    private string? AwaitedHere(string slug) =>
        string.Equals(Runs.Slug, slug, StringComparison.Ordinal) && !Runs.IsReading && !Runs.IsFailed && _awaitedRuns.TryGetValue(slug, out var run) ? run : null;

    // The awaited run's status as Sindri serves it now, through the run page's read (GET /sindri/workflow-runs/{run}); null when that read failed. The older page's
    // row follows what was read. A failed read is (null, true): the run is known, it could not be read.
    private async Task<(string? Status, bool Unread)> ReadAwaitedRun(Uri url, string run, CancellationToken cancellationToken)
    {
        var read = await Api.WorkflowRun(url, run, cancellationToken).ConfigureAwait(true);
        if (read.IsError)
        {
            return (null, true);
        }

        Runs.Reread(run, read.Value);
        return (read.Value.Status, false);
    }

    // The line under the Delete form's sentence: "waiting" while the open workflow's cancelled run is awaited, nothing otherwise. Any move of the confirm sets it again.
    private void ShowDeleteRunNews() => DeleteRunNewsText = IsDeleteOffForm && IsWaitingForDeleteRun ? Labels.WfDeleteRunWaiting : string.Empty;
}

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>
/// The Workflows page (<see cref="WorkflowsPageViewModel"/>, continued): Cancel the run in the Delete confirm's in-flight form (#4593). Sindri's 115 answer offers "or cancel the run",
/// so the form cancels the run it names, through the call the run page's Cancel run sends, and then shows the Delete form again.
/// </summary>
internal sealed partial class WorkflowsPageViewModel
{
    /// <summary>True while Cancel the run's call is on the way: the button shows "Cancelling…" and is off, and a second press does nothing.</summary>
    public bool IsCancellingDeleteRun { get; private set { Set(ref field, value); OnChanged(nameof(DeleteCancelRunText)); OnChanged(nameof(CanCancelDeleteRun)); } }

    /// <summary>The in-flight form's Cancel the run.</summary>
    public string DeleteCancelRunText => IsCancellingDeleteRun ? Labels.WfCancelRunBusy : Labels.WfDeleteCancelRun;

    /// <summary>True when Cancel the run can be pressed: the 115 answer named the run and no cancel is on the way. Without a run id it is off, as Open the run is, and the note says why.</summary>
    public bool CanCancelDeleteRun => CanOpenDeleteRun && !IsCancellingDeleteRun;

    /// <summary>What the Delete form says after Cancel the run: the cancel was sent, or the run had already ended; empty otherwise. Not a refusal, so it is not in the refusal's red.</summary>
    public string DeleteRunNewsText { get; private set { Set(ref field, value); OnChanged(nameof(HasDeleteRunNews)); } } = string.Empty;

    /// <summary>True when the Delete form holds the cancel's news.</summary>
    public bool HasDeleteRunNews => DeleteRunNewsText.Length > 0;

    /// <summary>
    /// The in-flight form's Cancel the run: asks the run the 115 answer named to stop. Sent once. A delivered cancel, or a run that had already ended, shows the Delete form again
    /// with a line saying which; the owner still presses Delete. Any other refusal is said in the form, which stays.
    /// </summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal async Task CancelDeleteRun(CancellationToken cancellationToken)
    {
        if (_url is not { } url || !CanCancelDeleteRun)
        {
            return;
        }

        var run = DeleteRunId;
        DeleteNoteText = string.Empty;
        IsCancellingDeleteRun = true;
        try
        {
            var cancelled = await Api.CancelWorkflowRun(url, run, cancellationToken).ConfigureAwait(true);
            if (!IsDeleteInFlightForm || !string.Equals(DeleteRunId, run, StringComparison.Ordinal))
            {
                return;   // the confirm was closed or is about another run now: the answer is not its news
            }

            var ended = cancelled.IsError && string.Equals(cancelled.Error.Code, RunAlreadyEnded, StringComparison.Ordinal);
            if (cancelled.IsError && !ended)
            {
                DeleteNoteText = Labels.WfCancelRefused(cancelled.Error);
                return;
            }

            SetDeleteForm(DeleteForm.Off);
            DeleteRunNewsText = ended ? Labels.WfCancelEnded : Labels.WfCancelSent;
        }
        finally
        {
            IsCancellingDeleteRun = false;
        }
    }

    // the news is about one press of Cancel the run: any move of the confirm, or a new Delete, drops it
    private void ForgetDeleteRunNews() => DeleteRunNewsText = string.Empty;
}

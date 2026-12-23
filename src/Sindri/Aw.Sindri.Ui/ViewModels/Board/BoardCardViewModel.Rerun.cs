namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>"Run again" and "Continue" on a card whose latest run failed (<see cref="BoardCardViewModel"/>, continued; issue 5976).</summary>
internal sealed partial class BoardCardViewModel
{
    private (string Run, string Text) _rerun = (string.Empty, string.Empty);   // the failed run a press was sent for, and what the panel says meanwhile

    // a done card has nothing left to run
    private BoardFailedStep? FailedStep => IsRunFailed && !IsDoneColumn ? BoardFailedStep.Of(_latestRun?.Error, _latestRun?.CurrentStepId) : null;

    // why: a code step often only reports what a step before it found ("link the PR first"), and a re-run from it would restore that old finding, so the run starts at its first step and reads the card again
    private string RerunFrom => FailedStep is not { } step ? string.Empty
        : !step.IsCode ? step.Node
        : RunSteps.Count > 0 ? RunSteps[0].Id : string.Empty;

    private bool RerunsFromStart => FailedStep is { IsCode: true } step && !string.Equals(RerunFrom, step.Node, StringComparison.Ordinal);

    /// <summary>True when the panel offers "Run again".</summary>
    public bool CanRerun => _ports.RerunStep is not null && CanOpenWorkflowRun && RerunFrom.Length > 0;

    /// <summary>True when the panel also offers "Continue": the step's session was lost or interrupted.</summary>
    public bool CanContinue => CanRerun && FailedStep is { CanContinue: true };

    /// <summary>What the button says: "Run again", or "Run again from the start" when that is where the run begins.</summary>
    public string RerunText => RerunsFromStart ? "Run again from the start" : "Run again";

    /// <summary>"Run again from Build" or "Run again from the start, at Read card", the button's accessible name.</summary>
    public string RerunName => RerunsFromStart ? $"{RerunText}, at {StepLabel(RerunFrom)}" : $"Run again from {StepLabel(RerunFrom)}";

    /// <summary>Which steps the button runs, its tooltip.</summary>
    public string RerunTip => RerunsFromStart
        ? "Starts at the first step, so the run reads the card again. Finished steps run again too."
        : "Starts the failed step over; the steps before it keep their results";

    /// <summary>"Continue Build", the button's accessible name.</summary>
    public string ContinueName => $"Continue {StepLabel(RerunFrom)}";

    /// <summary>What the panel says from a press until the board shows the new run; empty otherwise.</summary>
    public string RerunStatusText => string.Equals(_rerun.Run, LatestRunId, StringComparison.Ordinal) ? _rerun.Text : string.Empty;

    /// <summary>True from a press until the board shows the new run, or until a refusal.</summary>
    public bool IsRerunning => RerunStatusText.Length > 0;

    /// <summary>True when the two buttons can be pressed.</summary>
    public bool CanPressRerun => !IsRerunning;

    private string StepLabel(string node) => RunSteps.FirstOrDefault(s => string.Equals(s.Id, node, StringComparison.Ordinal))?.Label ?? node;

    /// <summary>Runs the failed run again. Sent once; a refusal shows as the card's note and the buttons come back.</summary>
    /// <param name="carryOn">True to continue the step on its saved branch, false to start it over.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the answer is shown.</returns>
    internal async Task RerunFailedStep(bool carryOn, CancellationToken cancellationToken)
    {
        if (IsRerunning || !(carryOn ? CanContinue : CanRerun) || _ports.RerunStep is not { } rerun)
        {
            return;
        }

        var run = LatestRunId;
        var after = string.Empty;
        NoteText = string.Empty;
        ShowRerun(run, Labels.WfRerunBusy);
        try
        {
            var sent = await rerun(run, RerunFrom, carryOn, cancellationToken).ConfigureAwait(true);
            var note = Labels.WfRerunNote(sent);
            if (sent.IsError || string.Equals(sent.Value.Status, "skipped", StringComparison.Ordinal))
            {
                NoteText = note;
            }
            else
            {
                after = note.Length > 0 ? note : Labels.WfRerunBusy;   // why: the card shows the failed run until the next read, and a second press would start a second run
            }
        }
        finally
        {
            ShowRerun(run, after);
        }
    }

    private void ShowRerun(string run, string text)
    {
        _rerun = (run, text);
        OnChanged(nameof(RerunStatusText));
        OnChanged(nameof(IsRerunning));
        OnChanged(nameof(CanPressRerun));
    }
}

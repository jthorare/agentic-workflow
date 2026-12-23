namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>"Run again" and "Continue" on a card whose latest run failed (<see cref="BoardCardViewModel"/>, continued; issue 5976).</summary>
internal sealed partial class BoardCardViewModel
{
    private (string Run, string Text) _rerun = (string.Empty, string.Empty);   // the failed run a press was sent for, and what the panel says meanwhile

    // a done card has nothing left to run
    private BoardFailedStep? FailedStep => IsRunFailed && !IsDoneColumn ? BoardFailedStep.Of(_latestRun?.Error, _latestRun?.CurrentStepId) : null;

    /// <summary>True when the panel offers "Run again" from the failed step.</summary>
    public bool CanRerun => _ports.RerunStep is not null && CanOpenWorkflowRun && FailedStep is { Node.Length: > 0 };

    /// <summary>True when the panel also offers "Continue": the step's session was lost or interrupted.</summary>
    public bool CanContinue => CanRerun && FailedStep is { CanContinue: true };

    /// <summary>What the button says.</summary>
    public string RerunText => _ports.RerunStep is null ? string.Empty : "Run again";

    /// <summary>"Run again from Build", the button's accessible name.</summary>
    public string RerunName => $"Run again from {FailedStepLabel}";

    /// <summary>"Continue Build", the button's accessible name.</summary>
    public string ContinueName => $"Continue {FailedStepLabel}";

    /// <summary>What the panel says from a press until the board shows the new run; empty otherwise.</summary>
    public string RerunStatusText => string.Equals(_rerun.Run, LatestRunId, StringComparison.Ordinal) ? _rerun.Text : string.Empty;

    /// <summary>True from a press until the board shows the new run, or until a refusal.</summary>
    public bool IsRerunning => RerunStatusText.Length > 0;

    /// <summary>True when the two buttons can be pressed.</summary>
    public bool CanPressRerun => !IsRerunning;

    private string FailedStepLabel => FailedStep is not { } step ? string.Empty
        : RunSteps.FirstOrDefault(s => string.Equals(s.Id, step.Node, StringComparison.Ordinal))?.Label ?? step.Node;

    /// <summary>Runs the failed run again from its failed step. Sent once; a refusal shows as the card's note and the buttons come back.</summary>
    /// <param name="carryOn">True to continue the step on its saved branch, false to start it over.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the answer is shown.</returns>
    internal async Task RerunFailedStep(bool carryOn, CancellationToken cancellationToken)
    {
        if (IsRerunning || !(carryOn ? CanContinue : CanRerun) || _ports.RerunStep is not { } rerun || FailedStep is not { } step)
        {
            return;
        }

        var run = LatestRunId;
        var after = string.Empty;
        NoteText = string.Empty;
        ShowRerun(run, Labels.WfRerunBusy);
        try
        {
            var sent = await rerun(run, step, carryOn, cancellationToken).ConfigureAwait(true);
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

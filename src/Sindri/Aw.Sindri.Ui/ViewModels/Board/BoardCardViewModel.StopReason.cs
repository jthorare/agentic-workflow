namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Why the card's latest run stopped and what to do next (<see cref="BoardCardViewModel"/>, continued).</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>Why the latest run stopped and what to do, or null while it has not: only a failed or waiting run has a reason.</summary>
    private BoardStopReason? StopReason =>
        IsRunFailed ? BoardStopReason.Failed(_latestRun?.Error)
        : IsRunWaiting ? BoardStopReason.Waiting(WaitingQuestion)
        : null;

    /// <summary>The reason the card draws under the run chip, or empty.</summary>
    public string StopReasonText => StopReason?.Short ?? string.Empty;

    /// <summary>What the owner does next, or empty.</summary>
    public string StopNextStep => StopReason?.NextStep ?? string.Empty;

    /// <summary>True when the run stopped and the card says why.</summary>
    public bool HasStopReason => StopReason is not null;

    /// <summary>True when the card's face shows why the run stopped. A done card doesn't: the reason stays in its details, and a question shows on the status line. A card with answer buttons draws the whole question above them instead.</summary>
    public bool HasCardStopReason => HasStopReason && !IsDoneColumn && !HasAnswerChoices;

    /// <summary>The detail panel's selectable text: the whole reason, the failed step and the run.</summary>
    public string StopDetail => BuildStopDetail();

    /// <summary>True when the panel draws <see cref="StopDetail"/>; a served question already has its own banner there.</summary>
    public bool HasStopDetail => (HasStopReason && !HasWaitingQuestion) || CancelledError.Length > 0;

    // why: a cancelled run is not a stop the card explains, but what it recorded stays readable in the panel
    private string CancelledError =>
        string.Equals(_latestRun?.Status, "cancelled", StringComparison.OrdinalIgnoreCase) ? BoardStopReason.Redact(_latestRun?.Error) : string.Empty;

    // a done card offers no "Run again", so it names no next step after a failure
    private string[] StopLines => StopReason is not { } stop ? ["Cancelled."]
        : IsRunFailed && IsDoneColumn ? [stop.Reason]
        : [stop.Reason, stop.NextStep];

    private string BuildStopDetail()
    {
        if (!HasStopDetail || _latestRun is not { } run)
        {
            return string.Empty;
        }

        List<string> lines = [.. StopLines];
        // why (issue 6809): the panel's box shows a few lines, and the error is what the person needs, so it comes right after what happened
        if (!IsRunWaiting && BoardStopReason.Redact(run.Error) is { Length: > 0 } error)
        {
            lines.Insert(1, $"Error: {error}");
        }

        if (BoardRunFormatting.ActiveStepLabel(run) is { Length: > 0 } step)
        {
            lines.Add($"{(IsRunFailed && !IsDoneColumn ? "Failed step" : "Step")}: {step}");
        }

        lines.Add($"Run: {LatestRunId}");

        return string.Join('\n', lines);
    }
}

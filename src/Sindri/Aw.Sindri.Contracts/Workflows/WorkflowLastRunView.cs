namespace Aw.Sindri.Contracts.Workflows;

/// <summary>A workflow's last run as the list serves it (#3683).</summary>
/// <param name="Run">The run id ("sum@1:499").</param>
/// <param name="Status">queued, running, waiting, succeeded, failed or cancelled.</param>
/// <param name="At">When the store recorded the run.</param>
public sealed record WorkflowLastRunView(string Run, string Status, DateTimeOffset At)
{
    /// <summary>'stopped', 'nothing' or another word for a succeeded run that says the work was not done, else null.</summary>
    public string? Outcome { get; init; }
}

namespace Aw.Sindri.Contracts.Workflows;

/// <summary>One of a workflow's last runs as the list serves it, newest first (#3683).</summary>
/// <param name="Run">The run id.</param>
/// <param name="Status">queued, running, waiting, succeeded, failed or cancelled.</param>
/// <param name="StartedAt">When it started.</param>
/// <param name="Seconds">How long it took, or null while it runs.</param>
public sealed record WorkflowRecentRunView(string Run, string Status, DateTimeOffset StartedAt, double? Seconds)
{
    /// <summary>'stopped', 'nothing' or another word for a succeeded run that says the work was not done, else null.</summary>
    public string? Outcome { get; init; }
}

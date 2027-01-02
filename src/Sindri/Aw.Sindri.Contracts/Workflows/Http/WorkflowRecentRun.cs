using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>One bar of the list row's strip.</summary>
/// <param name="Run">The run.</param>
/// <param name="Status">The run's status word.</param>
/// <param name="StartedAt">When it was recorded.</param>
/// <param name="Seconds">How long it took, or null while it has not ended.</param>
public sealed record WorkflowRecentRun(WorkflowRunId Run, string Status, DateTimeOffset StartedAt, double? Seconds)
{
    /// <summary>'stopped', 'nothing' or 'other' for a succeeded run that says the work was not done, else absent. Never the run's own sentence.</summary>
    public string? Outcome { get; init; }
}

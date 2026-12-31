using System.Text.Json.Nodes;
using Aw.Sindri.Contracts.Home.Http;
using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>What one wait found.</summary>
/// <param name="Run">The run.</param>
/// <param name="Status">The run's status as the run read gives it; ‘UnknownStatus’ when nothing could be read.</param>
/// <param name="Questions">The open questions newer than the caller's; empty unless <paramref name="Reason"/> is ‘Question’.</param>
/// <param name="Outputs">The outputs of an ended run, or null.</param>
/// <param name="Error">Why the run failed, or null.</param>
/// <param name="TimedOut">True when the run neither asked nor ended: call again.</param>
/// <param name="Reason">‘Question’, ‘Ended’, ‘Timeout’, ‘Stopping’ or ‘Unreachable’.</param>
/// <param name="WaitedSeconds">How long the call waited.</param>
public sealed record WaitForWorkflowRunResponse(
    WorkflowRunId Run,
    string Status,
    IReadOnlyList<WaitedQuestion> Questions,
    JsonNode? Outputs,
    string? Error,
    bool TimedOut,
    string Reason,
    int WaitedSeconds)
{
    /// <summary>How an ended run says it ended (its 'run_outcome' step), as the run read gives it; null without one and while the run goes on. A run answered "stop" has the status 'succeeded', and only this says that the work was not done (issue 6358).</summary>
    public RunOutcome? Outcome { get; init; }
}

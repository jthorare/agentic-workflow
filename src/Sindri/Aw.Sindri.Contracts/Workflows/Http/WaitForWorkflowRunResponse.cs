using System.Text.Json.Nodes;
using Aw.Sindri.Contracts.Home.Http;
using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>What one wait found.</summary>
/// <param name="Run">The run.</param>
/// <param name="Status">The run's status as the run read gives it; <c>UnknownStatus</c> when nothing could be read.</param>
/// <param name="Questions">The open questions newer than the caller's; empty unless <paramref name="Reason"/> is <c>Question</c>.</param>
/// <param name="Outputs">The outputs of an ended run, or null.</param>
/// <param name="Error">Why the run failed, or null.</param>
/// <param name="TimedOut">True when the run neither asked nor ended: call again.</param>
/// <param name="Reason"><c>Question</c>, <c>Ended</c>, <c>Timeout</c>, <c>Stopping</c> or <c>Unreachable</c>.</param>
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
    public RunOutcome? Outcome { get; init; }
}

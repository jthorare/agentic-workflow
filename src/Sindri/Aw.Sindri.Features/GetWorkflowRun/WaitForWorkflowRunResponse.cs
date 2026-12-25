using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Features.GetWorkflowRun;

/// <summary>What one wait found.</summary>
/// <param name="Run">The run.</param>
/// <param name="Status">The run's status as the run read gives it; <see cref="UnknownStatus"/> when nothing could be read.</param>
/// <param name="Questions">The open questions newer than the caller's; empty unless <paramref name="Reason"/> is <see cref="Question"/>.</param>
/// <param name="Outputs">The outputs of an ended run, or null.</param>
/// <param name="Error">Why the run failed, or null.</param>
/// <param name="TimedOut">True when the run neither asked nor ended: call again.</param>
/// <param name="Reason"><see cref="Question"/>, <see cref="Ended"/>, <see cref="Timeout"/>, <see cref="Stopping"/> or <see cref="Unreachable"/>.</param>
/// <param name="WaitedSeconds">How long the call waited.</param>
internal sealed record WaitForWorkflowRunResponse(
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

    /// <summary>The run asks something.</summary>
    internal const string Question = "question";

    /// <summary>The run succeeded, failed or was cancelled.</summary>
    internal const string Ended = "ended";

    /// <summary>The wait's limit passed first.</summary>
    internal const string Timeout = "timeout";

    /// <summary>Sindri is stopping; the run goes on after it is back.</summary>
    internal const string Stopping = "stopping";

    /// <summary>The CLI got no answer from Sindri for the whole wait.</summary>
    internal const string Unreachable = "unreachable";

    /// <summary>The status of an answer that read no run.</summary>
    internal const string UnknownStatus = "unknown";

    /// <summary>The answer that only says 'call again'.</summary>
    /// <param name="run">The run.</param>
    /// <param name="reason">Why there is nothing to say.</param>
    /// <param name="waitedSeconds">How long the call waited.</param>
    /// <returns>A timed-out answer.</returns>
    internal static WaitForWorkflowRunResponse CallAgain(WorkflowRunId run, string reason, int waitedSeconds) =>
        new(run, UnknownStatus, [], Outputs: null, Error: null, TimedOut: true, reason, waitedSeconds);

    /// <summary>What a read of the run says to a caller that saw the questions up to <paramref name="after"/>.</summary>
    /// <param name="read">The run read.</param>
    /// <param name="called">The open runs it called, directly or through others.</param>
    /// <param name="after">The highest question version the caller saw, 0 for none.</param>
    /// <param name="upTo">The ledger's last sequence before the first of these reads.</param>
    /// <param name="waitedSeconds">How long the call waited.</param>
    /// <returns>The end, the new questions, or a timed-out answer.</returns>
    internal static WaitForWorkflowRunResponse Of(GetWorkflowRunResponse read, IReadOnlyList<GetWorkflowRunResponse> called, long after, long upTo, int waitedSeconds)
    {
        if (read.Status == RunText.Of(WorkflowRunStatus.Succeeded) || read.Status == RunText.Of(WorkflowRunStatus.Failed) || read.Status == RunText.Of(WorkflowRunStatus.Cancelled))
        {
            return new(read.Id, read.Status, [], read.Outputs, read.Error, TimedOut: false, Ended, waitedSeconds) { Outcome = read.Outcome };
        }

        // why: the runs are read one after another, so a newer question may show in one and not yet in an earlier one; the caller's next 'after' would pass that one by
        WaitedQuestion[] asked = [.. called.Prepend(read)
            .SelectMany(static r => r.Nodes, static (r, n) => (Run: r.Id, Node: n))
            .Where(x => x.Node.Question is { } q && q.Ask > after && q.Ask <= upTo)
            .Select(static x => new WaitedQuestion(x.Run, x.Node.Node, x.Node.ItemIndex > 0 ? x.Node.ItemIndex : null, x.Node.Question!.Ask, x.Node.Question.Question, x.Node.Question.Choices, x.Node.Question.Observed, x.Node.Question.Recommended, x.Node.Question.FreeText))];
        return new(read.Id, read.Status, asked, Outputs: null, Error: null, asked.Length == 0, asked.Length == 0 ? Timeout : Question, waitedSeconds);
    }
}

using System.Globalization;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Graph.Resume;

/// <summary>Deterministic ledger idempotency keys and delivery ids for exact-once workflow resume (issue 5252).</summary>
public static class WorkflowResumeKeys
{
    /// <summary>The ledger key of the waiting 'workflow.question' event.</summary>
    /// <param name="run">The run.</param>
    /// <param name="node">The 'ask_owner' node.</param>
    /// <param name="item">The loop item index (1-based), or null.</param>
    /// <returns>The key.</returns>
    public static string Question(WorkflowRunId run, NodeId node, int? item) =>
        Scoped(EventTypes.WorkflowQuestion, run, node, item);

    /// <summary>The ledger key of the settled 'workflow.answered' event.</summary>
    /// <param name="run">The run.</param>
    /// <param name="node">The 'ask_owner' node.</param>
    /// <param name="item">The loop item index (1-based), or null.</param>
    /// <returns>The key.</returns>
    public static string Answered(WorkflowRunId run, NodeId node, int? item) =>
        Scoped(EventTypes.WorkflowAnswered, run, node, item);

    /// <summary>The unique ledger key of the durable 'workflow.resume.requested' claim for one question version (attempt 1).</summary>
    /// <param name="run">The run.</param>
    /// <param name="node">The 'ask_owner' node.</param>
    /// <param name="item">The loop item index (1-based), or null.</param>
    /// <param name="questionSequence">The ledger sequence of the 'workflow.question' event.</param>
    /// <returns>The key.</returns>
    public static string Intent(WorkflowRunId run, NodeId node, int? item, long questionSequence) =>
        Intent(run, node, item, questionSequence, attempt: 1);

    /// <summary>The unique ledger key of the durable 'workflow.resume.requested' claim for one question version and claim attempt.</summary>
    /// <param name="run">The run.</param>
    /// <param name="node">The 'ask_owner' node.</param>
    /// <param name="item">The loop item index (1-based), or null.</param>
    /// <param name="questionSequence">The ledger sequence of the 'workflow.question' event.</param>
    /// <param name="attempt">The 1-based claim attempt; attempt 1 keeps the base key, later attempts after a stopped guard add ':a&lt;attempt&gt;'.</param>
    /// <returns>The key.</returns>
    public static string Intent(WorkflowRunId run, NodeId node, int? item, long questionSequence, int attempt) =>
        attempt <= 1
            ? string.Create(CultureInfo.InvariantCulture, $"{Scoped(EventTypes.WorkflowResumeRequested, run, node, item)}:q{questionSequence}")
            : string.Create(CultureInfo.InvariantCulture, $"{Scoped(EventTypes.WorkflowResumeRequested, run, node, item)}:q{questionSequence}:a{attempt}");

    /// <summary>The unique ledger key of the terminal 'workflow.resume.stopped' settlement for one question version (attempt 1).</summary>
    /// <param name="run">The run.</param>
    /// <param name="node">The 'ask_owner' node.</param>
    /// <param name="item">The loop item index (1-based), or null.</param>
    /// <param name="questionSequence">The ledger sequence of the 'workflow.question' event.</param>
    /// <returns>The key.</returns>
    public static string Stopped(WorkflowRunId run, NodeId node, int? item, long questionSequence) =>
        Stopped(run, node, item, questionSequence, attempt: 1);

    /// <summary>The unique ledger key of the terminal 'workflow.resume.stopped' settlement for one question version and claim attempt.</summary>
    /// <param name="run">The run.</param>
    /// <param name="node">The 'ask_owner' node.</param>
    /// <param name="item">The loop item index (1-based), or null.</param>
    /// <param name="questionSequence">The ledger sequence of the 'workflow.question' event.</param>
    /// <param name="attempt">The 1-based claim attempt.</param>
    /// <returns>The key.</returns>
    public static string Stopped(WorkflowRunId run, NodeId node, int? item, long questionSequence, int attempt) =>
        attempt <= 1
            ? string.Create(CultureInfo.InvariantCulture, $"{Scoped(EventTypes.WorkflowResumeStopped, run, node, item)}:q{questionSequence}")
            : string.Create(CultureInfo.InvariantCulture, $"{Scoped(EventTypes.WorkflowResumeStopped, run, node, item)}:q{questionSequence}:a{attempt}");

    /// <summary>The deterministic Temporal update key passed to <see cref="Runs.IGraphRunAnswerer"/> so a retry after crash deduplicates at the engine.</summary>
    /// <param name="run">The run.</param>
    /// <param name="node">The 'ask_owner' node.</param>
    /// <param name="item">The loop item index (1-based), or null.</param>
    /// <param name="questionSequence">The ledger sequence of the 'workflow.question' event.</param>
    /// <returns>The delivery key.</returns>
    public static string DeliveryKey(WorkflowRunId run, NodeId node, int? item, long questionSequence) =>
        string.Create(CultureInfo.InvariantCulture, $"{Scoped("resume", run, node, item)}:q{questionSequence}");

    private static string Scoped(string prefix, WorkflowRunId run, NodeId node, int? item) =>
        item is { } at
            ? string.Create(CultureInfo.InvariantCulture, $"{prefix}:{run.Value}:{node.Value}:{at}")
            : $"{prefix}:{run.Value}:{node.Value}";
}

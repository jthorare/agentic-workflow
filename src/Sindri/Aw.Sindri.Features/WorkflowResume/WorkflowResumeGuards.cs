using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Resume;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.WorkflowResume;

/// <summary>
/// Evaluates the exact-once resume guards (issue 5252) before recording an intent and again before delivering to the workflow engine:
/// active run, matching attempt, non-replaced workflow, waiting node, matching question version, non-expired question, valid choice,
/// non-paused/matching-version board card, and unchanged worktree branch.
/// </summary>
internal sealed partial class WorkflowResumeGuards(
    IWorkflowStore workflows,
    IWorkflowRunStore runs,
    IViewReader views,
    WorkflowResumeLedger store,
    IWorktreeBranchReader branchReader,
    TimeProvider clock)
{
    /// <summary>Validated question context returned when every guard holds.</summary>
    internal sealed record GuardedQuestion(WorkflowQuestionPayload Question, string? BatchWorkflow);

    /// <summary>Checks every guard for a resume target; returns the open question payload or one actionable refusal.</summary>
    public async ValueTask<Result<GuardedQuestion>> Check(WorkflowResumeTarget target, CancellationToken cancellationToken)
    {
        var run = await runs.Get(target.Run, cancellationToken).ConfigureAwait(false);
        if (run.IsError)
        {
            return run.Error;
        }

        if (RunProblem(run.Value, target.ExpectedAttempt) is { } runRefused)
        {
            return runRefused;
        }

        if (await WorkflowProblem(run.Value, cancellationToken).ConfigureAwait(false) is { } workflowRefused)
        {
            return workflowRefused;
        }

        if (await NodeProblem(target.Run, target.Node, target.Item, cancellationToken).ConfigureAwait(false) is { } nodeRefused)
        {
            return nodeRefused;
        }

        var question = await QuestionCheck(target, cancellationToken).ConfigureAwait(false);
        if (question.IsError)
        {
            return question.Error;
        }

        var card = await ResolveAndCheckCard(run.Value, target.Card, target.ExpectedCardVersion, cancellationToken).ConfigureAwait(false);
        if (card.IsError)
        {
            return card.Error;
        }

        if (target.ExpectedBranch is not null && await BranchProblem(target.ExpectedBranch, target.Worktree, card.Value, cancellationToken).ConfigureAwait(false) is { } branchRefused)
        {
            return branchRefused;
        }

        return new GuardedQuestion(question.Value, question.Value.BatchWorkflow);
    }

    /// <summary>Inspects the node's stored run row to detect whether a pre-crash delivery already resumed the node (or whether it timed out).</summary>
    public async ValueTask<Result<NodeSettlement>> InspectNodeSettlement(WorkflowRunId runId, NodeId nodeId, int? item, string expectedBy, CancellationToken cancellationToken)
    {
        var nodes = await runs.NodeRuns(runId, cancellationToken).ConfigureAwait(false);
        if (nodes.IsError)
        {
            return nodes.Error;
        }

        var targetItem = item ?? 0;
        var row = nodes.Value.FirstOrDefault(n => n.NodeId == nodeId && n.ItemIndex == targetItem);
        if (row is null || row.Status != NodeRunStatus.Succeeded || string.IsNullOrWhiteSpace(row.Output))
        {
            return NodeSettlement.None;
        }

        var answeredBy = ReadAnsweredBy(row.Output);
        if (string.Equals(answeredBy, expectedBy, StringComparison.Ordinal))
        {
            return NodeSettlement.AlreadyDelivered;
        }

        return string.Equals(answeredBy, "timeout", StringComparison.Ordinal) ? NodeSettlement.TimedOut : NodeSettlement.None;
    }

    internal enum NodeSettlement
    {
        None = 0,
        AlreadyDelivered = 1,
        TimedOut = 2,
    }

    private static Error? RunProblem(WorkflowRun run, int? expectedAttempt)
    {
        if (run.Status is WorkflowRunStatus.Succeeded or WorkflowRunStatus.Failed or WorkflowRunStatus.Cancelled)
        {
            return SindriErrors.GraphRunEnded.With($"the run '{run.Id.Value}' already ended ({run.Status}); nothing was sent and prior evidence was preserved");
        }

        if (run.Status == WorkflowRunStatus.Queued)
        {
            return SindriErrors.GraphNotWaiting.With($"the run '{run.Id.Value}' is still queued and has not asked yet");
        }

        return expectedAttempt is { } expected && run.Id.Occurrence != expected
            ? SindriErrors.GraphWorkflowReplaced.With($"run '{run.Id.Value}' is attempt {run.Id.Occurrence.ToString(CultureInfo.InvariantCulture)}, not expected attempt {expected.ToString(CultureInfo.InvariantCulture)}; nothing was sent")
            : null;
    }

    private async ValueTask<Error?> WorkflowProblem(WorkflowRun run, CancellationToken cancellationToken)
    {
        var workflow = await workflows.Get(run.WorkflowId, cancellationToken).ConfigureAwait(false);
        if (workflow.IsError)
        {
            return workflow.Error;
        }

        var record = workflow.Value;
        if (record.ArchivedAt is not null)
        {
            return SindriErrors.GraphWorkflowReplaced.With($"workflow '{record.Slug.Value}' was archived; nothing was sent and prior evidence was preserved");
        }

        if (record.WasActivated && record.ActiveRevision != run.Revision)
        {
            var state = record.ActiveRevision is { } active
                ? $"replaced by active revision {active.ToString(CultureInfo.InvariantCulture)}"
                : "paused";
            return SindriErrors.GraphWorkflowReplaced.With($"workflow '{record.Slug.Value}' was {state} (run is on revision {run.Revision.ToString(CultureInfo.InvariantCulture)}); nothing was sent and prior evidence was preserved");
        }

        if (!record.WasActivated && record.ActiveRevision is null && record.LatestRevision != run.Revision)
        {
            return SindriErrors.GraphWorkflowReplaced.With($"workflow '{record.Slug.Value}' was replaced by revision {record.LatestRevision.ToString(CultureInfo.InvariantCulture)} (run is on revision {run.Revision.ToString(CultureInfo.InvariantCulture)}); nothing was sent and prior evidence was preserved");
        }

        return null;
    }

    private async ValueTask<Error?> NodeProblem(WorkflowRunId runId, NodeId nodeId, int? item, CancellationToken cancellationToken)
    {
        var nodes = await runs.NodeRuns(runId, cancellationToken).ConfigureAwait(false);
        if (nodes.IsError)
        {
            return nodes.Error;
        }

        var targetItem = item ?? 0;
        var row = nodes.Value.FirstOrDefault(n => n.NodeId == nodeId && n.ItemIndex == targetItem);
        if (row is null || row.Status == NodeRunStatus.Running)
        {
            return null;
        }

        if (row.Status == NodeRunStatus.Succeeded && string.Equals(ReadAnsweredBy(row.Output), "timeout", StringComparison.Ordinal))
        {
            return SindriErrors.GraphQuestionExpired.With($"node '{nodeId.Value}' of run '{runId.Value}' already timed out; nothing was sent and prior evidence was preserved");
        }

        return SindriErrors.GraphWorkflowReplaced.With($"node '{nodeId.Value}' of run '{runId.Value}' is no longer waiting (status: {row.Status}); nothing was sent and prior evidence was preserved");
    }

    private async ValueTask<Result<WorkflowQuestionPayload>> QuestionCheck(WorkflowResumeTarget target, CancellationToken cancellationToken)
    {
        var found = await store.Question(target.Run, target.Node, target.Item, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        if (found.Value is not { } question)
        {
            return SindriErrors.GraphQuestionVersionMismatch.With($"no open question exists for '{target.Node.Value}' of run '{target.Run.Value}'; nothing was sent");
        }

        if (question.Sequence != target.ExpectedQuestionSequence)
        {
            return SindriErrors.GraphQuestionVersionMismatch.With($"question version mismatch for '{target.Node.Value}' of run '{target.Run.Value}': expected sequence {target.ExpectedQuestionSequence.ToString(CultureInfo.InvariantCulture)}, live sequence is {question.Sequence.ToString(CultureInfo.InvariantCulture)}; reload and retry");
        }

        if (question.Payload.TimeoutAt is { } timeoutAt && clock.GetUtcNow() >= timeoutAt)
        {
            return SindriErrors.GraphQuestionExpired.With($"question at '{target.Node.Value}' expired at {timeoutAt:O}; nothing was sent and prior evidence was preserved");
        }

        return AskOwnerBlock.CheckAnswer(question.Payload.Choices, target.Text, target.Choice) is { } invalidAnswer
            ? SindriErrors.InvalidInput.With(invalidAnswer)
            : question.Payload;
    }

    private static string? ReadAnsweredBy(string? output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return null;
        }

        try
        {
            var node = JsonNode.Parse(output) as JsonObject;
            return node?["answeredBy"] is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;
        }
        catch (JsonException)   // boundary: malformed output cannot confirm pre-crash delivery
        {
            return null;
        }
    }
}

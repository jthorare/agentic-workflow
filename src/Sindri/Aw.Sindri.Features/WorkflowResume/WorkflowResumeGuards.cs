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
    private const string TimeoutActor = "timeout";

    /// <summary>Checks every guard for a resume target; returns the open question payload or one actionable refusal.</summary>
    public async ValueTask<Result<WorkflowQuestionPayload>> Check(WorkflowResumeTarget target, CancellationToken cancellationToken)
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

        return question.Value;
    }

    /// <summary>Inspects the node's stored run row to detect whether a pre-crash delivery already resumed the node (or whether it timed out).</summary>
    public async ValueTask<Result<NodeSettlementResult>> InspectNodeSettlement(WorkflowRunId runId, NodeId nodeId, int? item, string expectedBy, CancellationToken cancellationToken)
    {
        var found = await FindNodeRun(runId, nodeId, item, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var row = found.Value;
        if (row is null || row.Status != NodeRunStatus.Succeeded || string.IsNullOrWhiteSpace(row.Output))
        {
            return new NodeSettlementResult(NodeSettlement.None, DeliveredAnswer: null);
        }

        var (answeredBy, deliveredAnswer) = ReadAnswerOutput(row.Output);
        if (string.Equals(answeredBy, expectedBy, StringComparison.Ordinal))
        {
            return new NodeSettlementResult(NodeSettlement.AlreadyDelivered, deliveredAnswer);
        }

        return string.Equals(answeredBy, TimeoutActor, StringComparison.Ordinal)
            ? new NodeSettlementResult(NodeSettlement.TimedOut, DeliveredAnswer: null)
            : new NodeSettlementResult(NodeSettlement.None, DeliveredAnswer: null);
    }

    private static readonly HashSet<string> _terminalGuardCodes = new(StringComparer.Ordinal)
    {
        SindriErrors.GraphQuestionVersionMismatch.Code,
        SindriErrors.GraphQuestionExpired.Code,
        SindriErrors.GraphResumeBranchChanged.Code,
        SindriErrors.GraphResumeCardPaused.Code,
        SindriErrors.GraphWorkflowReplaced.Code,
        SindriErrors.GraphResumeAlreadyClaimed.Code,
        SindriErrors.GraphNotFound.Code,
        SindriErrors.GraphRunNotFound.Code,
        SindriErrors.GraphRunEnded.Code,
        SindriErrors.GraphNotWaiting.Code,
        SindriErrors.InvalidInput.Code,
        SindriErrors.AuthRefused.Code,
    };

    /// <summary>
    /// True when <paramref name="error"/> is a deterministic guard or domain refusal that should settle as 'workflow.resume.stopped'.
    /// False for transient infrastructure/view/ledger/lease errors that must defer and retry cleanly without stopping the intent.
    /// </summary>
    public static bool IsTerminalGuardError(Error error) => _terminalGuardCodes.Contains(error.Code);

    internal enum NodeSettlement
    {
        None = 0,
        AlreadyDelivered = 1,
        TimedOut = 2,
    }

    internal sealed record NodeSettlementResult(NodeSettlement State, string? DeliveredAnswer);

    private async ValueTask<Result<NodeRun?>> FindNodeRun(WorkflowRunId runId, NodeId nodeId, int? item, CancellationToken cancellationToken)
    {
        var nodes = await runs.NodeRuns(runId, cancellationToken).ConfigureAwait(false);
        if (nodes.IsError)
        {
            return nodes.Error;
        }

        var targetItem = item ?? 0;
        return nodes.Value.FirstOrDefault(n => n.NodeId == nodeId && n.ItemIndex == targetItem);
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
        var found = await FindNodeRun(runId, nodeId, item, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var row = found.Value;
        if (row is null || row.Status == NodeRunStatus.Running)
        {
            return null;
        }

        if (row.Status == NodeRunStatus.Succeeded && string.Equals(ReadAnswerOutput(row.Output).AnsweredBy, TimeoutActor, StringComparison.Ordinal))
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

        return AskOwnerBlock.CheckAnswer(question.Payload.Choices, target.Text, target.Choice, question.Payload.FreeText) is { } invalidAnswer
            ? SindriErrors.InvalidInput.With(invalidAnswer)
            : question.Payload;
    }

    private static (string? AnsweredBy, string? Answer) ReadAnswerOutput(string? output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return (null, null);
        }

        try
        {
            if (JsonNode.Parse(output) is not JsonObject node)
            {
                return (null, null);
            }

            var by = node["answeredBy"] is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;
            var answer = node["answer"] is JsonValue a && a.GetValueKind() == JsonValueKind.String ? a.GetValue<string>() : null;
            return (by, answer);
        }
        catch (JsonException)   // boundary: malformed output cannot confirm pre-crash delivery
        {
            return (null, null);
        }
    }
}

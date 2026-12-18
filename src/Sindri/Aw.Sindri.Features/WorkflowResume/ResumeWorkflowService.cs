using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Resume;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Lease;

namespace Aw.Sindri.Features.WorkflowResume;

/// <summary>
/// Exact-once owner resume of a waiting workflow node (POST /sindri/workflow-runs/{run}/nodes/{node}/resume, issue 5252):
/// enforces owner actor, validates all guards, acquires the in-process single-flight gate, atomically persists 'workflow.resume.requested'
/// (so two racing clients cannot both proceed), re-checks guards before Phase 2 delivery, delivers with deterministic DeliveryKey, and settles 'workflow.answered'.
/// </summary>
internal sealed class ResumeWorkflowService(
    WorkflowResumeGuards guards,
    WorkflowResumeLedger store,
    IGraphRunAnswerer answerer,
    ICallerContextAccessor callers,
    IWorkflowResumeSwitch resumeSwitch,
    WorkflowResumeDeliveryGate gate) : IService<ResumeWorkflowRequest, ResumeWorkflowResponse>
{
    private const int AnswerMax = 4000;

    private sealed record ClaimedIntent(WorkflowResumeIntentPayload Intent, string RawAnswer, LeaseGrant Grant, long IntentSequence);

    public async ValueTask<Result<ResumeWorkflowResponse>> Handle(ResumeWorkflowRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (ActorRefusal(request) is { } actorRefused)
        {
            return actorRefused;
        }

        if (resumeSwitch.Off)
        {
            return SindriErrors.GraphResumeDisabled.With("exact-once workflow resume is turned off (AW_SINDRI_NO_WORKFLOW_RESUME=1); existing cards, decisions and history are untouched");
        }

        var answer = AnswerOf(request);
        if (answer.IsError)
        {
            return answer.Error;
        }

        var lease = store.Lease();
        if (lease.IsError)
        {
            return lease.Error;
        }

        if (await AlreadyAnswered(request, cancellationToken).ConfigureAwait(false) is { } answeredRefused)
        {
            return answeredRefused;
        }

        var checkedBefore = await guards.Check(WorkflowResumeTarget.From(request), cancellationToken).ConfigureAwait(false);
        if (checkedBefore.IsError)
        {
            return checkedBefore.Error;
        }

        var actor = callers.Current?.Actor ?? "human:http";
        var intent = BuildIntent(request, actor, checkedBefore.Value.BatchWorkflow);
        return await ClaimAndDeliver(intent, request, answer.Value, lease.Value, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<ResumeWorkflowResponse>> ClaimAndDeliver(
        WorkflowResumeIntentPayload intent,
        ResumeWorkflowRequest request,
        string rawAnswer,
        LeaseGrant grant,
        CancellationToken cancellationToken)
    {
        var intentKey = WorkflowResumeKeys.Intent(intent.Run, intent.Node, intent.Item, intent.QuestionSequence);
        using var held = await gate.Acquire(intentKey, cancellationToken).ConfigureAwait(false);

        // Phase 1: atomic unique-index claim in ledger. Only one racing client gets AlreadyRecorded = false.
        var claimed = await store.ClaimIntent(intent, grant, cancellationToken).ConfigureAwait(false);
        if (claimed.IsError)
        {
            return claimed.Error;
        }

        if (claimed.Value.AlreadyRecorded)
        {
            return SindriErrors.GraphResumeAlreadyClaimed.With($"question at '{intent.Node.Value}' of run '{intent.Run.Value}' (seq {intent.QuestionSequence.ToString(CultureInfo.InvariantCulture)}) was already claimed by another client; nothing else was sent");
        }

        // Re-check guards right before Phase 2 delivery (matches formal model ClientStopOnGuard).
        var checkedAfter = await guards.Check(WorkflowResumeTarget.From(request), cancellationToken).ConfigureAwait(false);
        if (checkedAfter.IsError)
        {
            _ = await store.RecordStopped(intent, checkedAfter.Error, grant, cancellationToken).ConfigureAwait(false);
            return checkedAfter.Error;
        }

        return await DeliverAndSettle(new ClaimedIntent(intent, rawAnswer, grant, claimed.Value.Sequence), request, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<ResumeWorkflowResponse>> DeliverAndSettle(
        ClaimedIntent claimed,
        ResumeWorkflowRequest request,
        CancellationToken cancellationToken)
    {
        var intent = claimed.Intent;
        var graphAnswer = new GraphAnswer(intent.Run, intent.Node, request.Text, request.Choice, intent.By)
        {
            Item = intent.Item,
            BatchWorkflow = intent.BatchWorkflow,
            DeliveryKey = intent.DeliveryKey,
        };
        var delivered = await answerer.Answer(graphAnswer, cancellationToken).ConfigureAwait(false);
        if (delivered.IsError)
        {
            return await HandleDeliveryFailure(claimed, delivered.Error, cancellationToken).ConfigureAwait(false);
        }

        var settled = await store.RecordAnswered(intent, claimed.RawAnswer, claimed.Grant, cancellationToken).ConfigureAwait(false);
        return settled.IsError
            ? SindriErrors.ServiceFailed.With($"the workflow resumed, but the ledger could not record 'workflow.answered': {settled.Error.Message}")
            : new ResumeWorkflowResponse(intent.Run, intent.Node, intent.QuestionSequence, claimed.RawAnswer, intent.By, "resumed", claimed.IntentSequence) { Item = intent.Item };
    }

    private async ValueTask<Result<ResumeWorkflowResponse>> HandleDeliveryFailure(
        ClaimedIntent claimed,
        Error failure,
        CancellationToken cancellationToken)
    {
        if (IsTransient(failure))
        {
            return failure;   // intent remains durably pending in the ledger for WorkflowResumeReconciler
        }

        var intent = claimed.Intent;
        var settled = await guards.InspectNodeSettlement(intent.Run, intent.Node, intent.Item, intent.By, cancellationToken).ConfigureAwait(false);
        if (settled.IsSuccess && settled.Value == WorkflowResumeGuards.NodeSettlement.AlreadyDelivered)
        {
            _ = await store.RecordAnswered(intent, claimed.RawAnswer, claimed.Grant, cancellationToken).ConfigureAwait(false);
            return new ResumeWorkflowResponse(intent.Run, intent.Node, intent.QuestionSequence, claimed.RawAnswer, intent.By, "resumed", claimed.IntentSequence) { Item = intent.Item };
        }

        _ = await store.RecordStopped(intent, failure, claimed.Grant, cancellationToken).ConfigureAwait(false);
        return failure;
    }

    private Error? ActorRefusal(ResumeWorkflowRequest request)
    {
        if (OwnerCaller.Refusal(callers, "Resuming a workflow") is { } ownerRefused)
        {
            return ownerRefused;
        }

        var actor = callers.Current?.Actor ?? string.Empty;
        return request.ExpectedActor is { } expected && !string.Equals(expected, actor, StringComparison.Ordinal)
            ? SindriErrors.AuthRefused.With($"expected actor '{expected}', but the caller is '{actor}'; nothing was sent")
            : null;
    }

    private async ValueTask<Error?> AlreadyAnswered(ResumeWorkflowRequest request, CancellationToken cancellationToken)
    {
        var answered = await store.IsAnswered(request.Run, request.Node, request.Item, cancellationToken).ConfigureAwait(false);
        if (answered.IsError)
        {
            return answered.Error;
        }

        return answered.Value
            ? SindriErrors.GraphResumeAlreadyClaimed.With($"question at '{request.Node.Value}' of run '{request.Run.Value}' was already answered; nothing else was sent")
            : null;
    }

    private static Result<string> AnswerOf(ResumeWorkflowRequest request)
    {
        if (IndexProblem(request) is { } indexError)
        {
            return indexError;
        }

        var text = string.IsNullOrWhiteSpace(request.Text) ? null : request.Text;
        var choice = string.IsNullOrWhiteSpace(request.Choice) ? null : request.Choice;
        if ((text ?? choice) is not { } given || (text is not null && choice is not null))
        {
            return SindriErrors.InvalidInput.With("an answer is exactly one of text and choice");
        }

        return given.Length > AnswerMax
            ? SindriErrors.InvalidInput.With($"the answer is {given.Length.ToString(CultureInfo.InvariantCulture)} characters long; the most is {AnswerMax.ToString(CultureInfo.InvariantCulture)}")
            : given;
    }

    private static Error? IndexProblem(ResumeWorkflowRequest request) =>
        request.ExpectedQuestionSequence < 1
            ? SindriErrors.InvalidInput.With("questionSequence must be 1 or more (the ledger sequence of the open question)")
            : request.Item is { } item && item < 1
                ? SindriErrors.InvalidInput.With("loop item index must be 1 or more")
                : null;

    private static WorkflowResumeIntentPayload BuildIntent(ResumeWorkflowRequest request, string actor, string? batchWorkflow) =>
        new(request.Run, request.Node, request.ExpectedQuestionSequence, request.Text, request.Choice, actor,
            WorkflowResumeKeys.DeliveryKey(request.Run, request.Node, request.Item, request.ExpectedQuestionSequence))
        {
            Item = request.Item,
            BatchWorkflow = batchWorkflow,
            ExpectedAttempt = request.ExpectedAttempt,
            Card = request.Card,
            ExpectedCardVersion = request.ExpectedCardVersion,
            ExpectedBranch = request.ExpectedBranch,
            Worktree = request.Worktree,
        };

    private static bool IsTransient(Error error) =>
        string.Equals(error.Code, SindriErrors.EngineUnavailable.Code, StringComparison.Ordinal)
        || string.Equals(error.Code, SindriErrors.ApiTimeout.Code, StringComparison.Ordinal);
}

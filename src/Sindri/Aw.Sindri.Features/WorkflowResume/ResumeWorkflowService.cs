using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Resume;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Lease;

namespace Aw.Sindri.Features.WorkflowResume;

/// <summary>
/// Exact-once owner resume of a waiting workflow node (POST /sindri/workflow-runs/{run}/nodes/{node}/resume, issue 5252):
/// enforces owner actor, normalizes text/choice, acquires the in-process single-flight gate, checks guards before claiming,
/// atomically persists 'workflow.resume.requested' under an attempt-scoped unique key, re-checks guards before Phase 2 delivery,
/// and delegates delivery + settlement to <see cref="WorkflowResumeDeliverer"/>.
/// </summary>
internal sealed class ResumeWorkflowService(
    WorkflowResumeGuards guards,
    WorkflowResumeLedger store,
    WorkflowResumeDeliverer deliverer,
    ICallerContextAccessor callers,
    IWorkflowResumeSwitch resumeSwitch,
    WorkflowResumeDeliveryGate gate) : IService<ResumeWorkflowRequest, ResumeWorkflowResponse>
{
    private const int AnswerMax = 4000;

    private sealed record NormalizedInput(string? Text, string? Choice, string RawAnswer);

    private sealed record ClaimedWork(WorkflowResumeIntentPayload Intent, ResumeWorkflowRequest Request, NormalizedInput Input, LeaseGrant Grant, long IntentSequence);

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

        var normalized = AnswerOf(request);
        if (normalized.IsError)
        {
            return normalized.Error;
        }

        var lease = store.Lease();
        if (lease.IsError)
        {
            return lease.Error;
        }

        return await ClaimAndDeliver(request, normalized.Value, lease.Value, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<ResumeWorkflowResponse>> ClaimAndDeliver(
        ResumeWorkflowRequest request,
        NormalizedInput input,
        LeaseGrant grant,
        CancellationToken cancellationToken)
    {
        var gateKey = WorkflowResumeKeys.Intent(request.Run, request.Node, request.Item, request.ExpectedQuestionSequence);
        using var held = await gate.Acquire(gateKey, cancellationToken).ConfigureAwait(false);

        if (await AlreadyAnswered(request, cancellationToken).ConfigureAwait(false) is { } answeredRefused)
        {
            return answeredRefused;
        }

        var slot = await store.NextAttempt(request.Run, request.Node, request.Item, request.ExpectedQuestionSequence, cancellationToken).ConfigureAwait(false);
        if (slot.IsError)
        {
            return slot.Error;
        }

        if (slot.Value.AlreadyClaimed)
        {
            return ClaimedConflict(request);
        }

        var actor = callers.Current?.Actor ?? "human:http";
        var checkedBefore = await Open(request, input, actor, cancellationToken).ConfigureAwait(false);
        if (checkedBefore.IsError)
        {
            return checkedBefore.Error;
        }

        var intent = BuildIntent(request, input, actor, checkedBefore.Value.BatchWorkflow, slot.Value.Attempt);
        var claimed = await store.ClaimIntent(intent, grant, cancellationToken).ConfigureAwait(false);
        if (claimed.IsError)
        {
            return claimed.Error;
        }

        if (claimed.Value.AlreadyRecorded)
        {
            return ClaimedConflict(request);
        }

        return await VerifyAndDeliver(new ClaimedWork(intent, request, input, grant, claimed.Value.Sequence), cancellationToken).ConfigureAwait(false);
    }

    // the guards, and who may answer a question that is for the owner only
    private async ValueTask<Result<WorkflowQuestionPayload>> Open(
        ResumeWorkflowRequest request, NormalizedInput input, string actor, CancellationToken cancellationToken)
    {
        var question = await guards.Check(TargetFor(request, input), cancellationToken).ConfigureAwait(false);
        return question is { IsError: false, Value.HumanOnly: true }
            && QuestionDelivery.HumanOnlyRefusal(new GraphAnswer(request.Run, request.Node, input.Text, input.Choice, actor)) is { } notOwner
                ? notOwner
                : question;
    }

    private async ValueTask<Result<ResumeWorkflowResponse>> VerifyAndDeliver(
        ClaimedWork claimed,
        CancellationToken cancellationToken)
    {
        var (intent, request, input, grant, intentSequence) = claimed;
        var checkedAfter = await guards.Check(TargetFor(request, input), cancellationToken).ConfigureAwait(false);
        if (checkedAfter.IsError)
        {
            if (!WorkflowResumeGuards.IsTerminalGuardError(checkedAfter.Error))
            {
                return checkedAfter.Error;   // transient storage/view error: leave intent pending for reconciler
            }

            var stopped = await store.RecordStopped(intent, checkedAfter.Error, grant, cancellationToken).ConfigureAwait(false);
            return stopped.IsError
                ? SindriErrors.ServiceFailed.With($"guard refused ({checkedAfter.Error.Code}) and the ledger could not mark the intent stopped: {stopped.Error.Message}")
                : checkedAfter.Error;
        }

        var work = new WorkflowResumeDeliverer.DeliveryWork(intent, input.Text, input.Choice, intent.BatchWorkflow);
        var outcome = await deliverer.DeliverAndSettle(work, grant, cancellationToken).ConfigureAwait(false);
        if (outcome.IsError)
        {
            return outcome.Error;
        }

        return outcome.Value.Outcome is WorkflowResumeDeliverer.DeliveryOutcome.Resumed or WorkflowResumeDeliverer.DeliveryOutcome.AlreadyDelivered
            ? new ResumeWorkflowResponse(intent.Run, intent.Node, intent.QuestionSequence, outcome.Value.Answer ?? input.RawAnswer, intent.By, "resumed", intentSequence) { Item = intent.Item }
            : outcome.Value.Error ?? SindriErrors.ServiceFailed.With("workflow resume did not deliver");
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

    private static Error ClaimedConflict(ResumeWorkflowRequest request) =>
        SindriErrors.GraphResumeAlreadyClaimed.With($"question at '{request.Node.Value}' of run '{request.Run.Value}' (seq {request.ExpectedQuestionSequence.ToString(CultureInfo.InvariantCulture)}) was already claimed by another client; nothing else was sent");

    private static Result<NormalizedInput> AnswerOf(ResumeWorkflowRequest request)
    {
        if (IndexProblem(request) is { } indexError)
        {
            return indexError;
        }

        var (text, choice, answer) = WorkflowResumeDeliverer.NormalizeAnswer(request.Text, request.Choice);
        if (string.IsNullOrEmpty(answer) || (text is not null && choice is not null))
        {
            return SindriErrors.InvalidInput.With("an answer is exactly one of text and choice");
        }

        return answer.Length > AnswerMax
            ? SindriErrors.InvalidInput.With($"the answer is {answer.Length.ToString(CultureInfo.InvariantCulture)} characters long; the most is {AnswerMax.ToString(CultureInfo.InvariantCulture)}")
            : new NormalizedInput(text, choice, answer);
    }

    private static Error? IndexProblem(ResumeWorkflowRequest request) =>
        request.ExpectedQuestionSequence < 1
            ? SindriErrors.InvalidInput.With("questionSequence must be 1 or more (the ledger sequence of the open question)")
            : request.Item is { } item && item < 1
                ? SindriErrors.InvalidInput.With("loop item index must be 1 or more")
                : null;

    private static WorkflowResumeTarget TargetFor(ResumeWorkflowRequest request, NormalizedInput input) =>
        WorkflowResumeTarget.From(request) with { Text = input.Text, Choice = input.Choice };

    private static WorkflowResumeIntentPayload BuildIntent(ResumeWorkflowRequest request, NormalizedInput input, string actor, string? batchWorkflow, int attempt) =>
        new(request.Run, request.Node, request.ExpectedQuestionSequence, input.Text, input.Choice, actor,
            WorkflowResumeKeys.DeliveryKey(request.Run, request.Node, request.Item, request.ExpectedQuestionSequence))
        {
            Item = request.Item,
            BatchWorkflow = batchWorkflow,
            ExpectedAttempt = request.ExpectedAttempt,
            Card = request.Card,
            ExpectedCardVersion = request.ExpectedCardVersion,
            ExpectedBranch = request.ExpectedBranch,
            Worktree = request.Worktree,
            ClaimAttempt = attempt > 1 ? attempt : null,
        };
}

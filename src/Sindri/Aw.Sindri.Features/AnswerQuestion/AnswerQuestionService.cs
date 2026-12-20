using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Triage;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.AnswerQuestion;

/// <summary>
/// Answers a question by run and node ('sindri answer', the workflow_answer tool). Any caller may answer a low-risk question, and the answer carries the caller's actor. A high-risk question (a push, merge,
/// deploy, delete or extra usage, or an unknown verb the asking node declared; <see cref="TriageRules"/>) is the owner's, at the keyboard or on a paired device (<see cref="OwnerApproval"/>): a session or service gets 'SND-TRIAGE-001' before anything is stored, so the question stays open. A question whose
/// risk the views can't confirm counts as high, so a gap in the views never opens a door. <see cref="QuestionDelivery"/> then checks, delivers and records the answer.
/// </summary>
/// <param name="delivery">Delivers the answer.</param>
/// <param name="callers">The caller's class.</param>
/// <param name="views">Reads the triage row, which holds the question's risk.</param>
internal sealed class AnswerQuestionService(QuestionDelivery delivery, ICallerContextAccessor callers, IViewReader views) : IService<AnswerQuestionRequest, AnswerQuestionResponse>
{
    public async ValueTask<Result<AnswerQuestionResponse>> Handle(AnswerQuestionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerApproval.Refusal(callers, "answering a high-risk question") is not null && await HighRisk(request, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        var delivered = await delivery.Deliver(new GraphAnswer(request.Run, request.Node, request.Text, request.Choice, request.By) { Item = request.Item }, request.Ask, cancellationToken).ConfigureAwait(false);
        return delivered.IsError ? delivered.Error : new AnswerQuestionResponse(request.Run, request.Node, delivered.Value, request.By);
    }

    /// <summary>For a caller that isn't the owner: null when the stored triage row says low risk, else 'SND-TRIAGE-001' (or the read's error).</summary>
    private async ValueTask<Error?> HighRisk(AnswerQuestionRequest request, CancellationToken cancellationToken)
    {
        var key = TriageRules.KeyOf(request.Run, request.Node, request.Item);
        var row = await views.Get<InboxTriageRow>(ViewNames.InboxTriage, key, cancellationToken).ConfigureAwait(false);
        if (row.IsError)
        {
            return row.Error;
        }

        return row.Value is { Risk: TriageRisk.Low }
            ? null
            : SindriErrors.TriageHighRisk.With(row.Value is null
                ? "the question's risk isn't known yet, so it is held for the person at the keyboard (fix: wait a moment and answer again, or answer from your own terminal, the app or a paired device)"
                : "a high-risk question is for the person at the keyboard (fix: answer it from your own terminal, the app or a paired device)");
    }
}

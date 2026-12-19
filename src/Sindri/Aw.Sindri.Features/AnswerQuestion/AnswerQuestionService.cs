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
/// Answers a question by run and node ('sindri answer', the workflow_answer tool): only the person at the keyboard may (Boards PR 7). A session or service gets 'SND-AUTH-002', and
/// 'SND-TRIAGE-001' when the question is a high-risk one; <see cref="QuestionDelivery"/> then checks, delivers and records the answer. The inbox-triage workflow answers through its own port, not here.
/// </summary>
/// <param name="delivery">Delivers the answer.</param>
/// <param name="callers">The caller's class.</param>
/// <param name="views">Reads the triage row, to name a refused high-risk answer.</param>
internal sealed class AnswerQuestionService(QuestionDelivery delivery, ICallerContextAccessor callers, IViewReader views) : IService<AnswerQuestionRequest, AnswerQuestionResponse>
{
    public async ValueTask<Result<AnswerQuestionResponse>> Handle(AnswerQuestionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.Refusal(callers, "answering a question") is { } refused)
        {
            return await Refused(request, refused, cancellationToken).ConfigureAwait(false);
        }

        var delivered = await delivery.Deliver(new GraphAnswer(request.Run, request.Node, request.Text, request.Choice, request.By) { Item = request.Item }, request.Ask, cancellationToken).ConfigureAwait(false);
        return delivered.IsError ? delivered.Error : new AnswerQuestionResponse(request.Run, request.Node, delivered.Value, request.By);
    }

    /// <summary>A non-human caller: 'SND-TRIAGE-001' when the stored triage row says high risk, else the plain refusal.</summary>
    private async ValueTask<Result<AnswerQuestionResponse>> Refused(AnswerQuestionRequest request, Error plain, CancellationToken cancellationToken)
    {
        var key = TriageRules.KeyOf(request.Run, request.Node, request.Item);
        var row = await views.Get<InboxTriageRow>(ViewNames.InboxTriage, key, cancellationToken).ConfigureAwait(false);
        return row is { IsError: false, Value.Risk: TriageRisk.High }
            ? SindriErrors.TriageHighRisk.With("a high-risk question is for the person at the keyboard (fix: answer it from your own terminal or the app)")
            : plain;
    }
}

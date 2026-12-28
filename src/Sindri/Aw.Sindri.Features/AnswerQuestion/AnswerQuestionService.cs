using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Triage;

namespace Aw.Sindri.Features.AnswerQuestion;

/// <summary>
/// Answers a question by run and node ('sindri answer', the workflow_answer tool). Any caller may answer a low-risk question, and the answer carries the caller's actor. A high-risk question (a push, merge,
/// deploy, delete or extra usage, or an unknown verb the asking node declared; <see cref="TriageRules"/>) is for the owner, at the keyboard or on a paired device, or for an agent session (<see cref="OwnerApproval"/>): a service or a caller with no device gets 'SND-TRIAGE-001' before anything is stored, so the question stays open. A question whose
/// risk the views can't confirm counts as high, so a gap in the views never opens a door. <see cref="QuestionDelivery"/> then checks, delivers and records the answer.
/// </summary>
/// <param name="answers">Checks the caller, then delivers the answer.</param>
internal sealed class AnswerQuestionService(CallerAnswers answers) : IService<AnswerQuestionRequest, AnswerQuestionResponse>
{
    public async ValueTask<Result<AnswerQuestionResponse>> Handle(AnswerQuestionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var delivered = await answers.Deliver(new GraphAnswer(request.Run, request.Node, request.Text, request.Choice, request.By) { Item = request.Item, Note = request.Note }, request.Ask, cancellationToken).ConfigureAwait(false);
        return delivered.IsError ? delivered.Error : new AnswerQuestionResponse(request.Run, request.Node, delivered.Value, request.By);
    }
}

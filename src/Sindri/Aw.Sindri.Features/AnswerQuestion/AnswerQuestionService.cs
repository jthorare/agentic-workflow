using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Features.AnswerQuestion;

/// <summary>Answers a question by run and node ('sindri answer', the workflow_answer tool): any caller may, and <see cref="QuestionDelivery"/> checks, delivers and records it.</summary>
/// <param name="delivery">Delivers the answer.</param>
internal sealed class AnswerQuestionService(QuestionDelivery delivery) : IService<AnswerQuestionRequest, AnswerQuestionResponse>
{
    public async ValueTask<Result<AnswerQuestionResponse>> Handle(AnswerQuestionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var delivered = await delivery.Deliver(new GraphAnswer(request.Run, request.Node, request.Text, request.Choice, request.By) { Item = request.Item }, request.Ask, cancellationToken).ConfigureAwait(false);
        return delivered.IsError ? delivered.Error : new AnswerQuestionResponse(request.Run, request.Node, delivered.Value, request.By);
    }
}

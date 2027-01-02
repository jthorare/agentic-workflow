using Aw.Kernel;
using Aw.Sindri.Contracts;

namespace Aw.Sindri.Ui.Api;

// Only the phone answers workflow questions through this client so far, so it is not on ISindriApi.
internal sealed partial class SindriApiClient
{
    internal Task<Result<QuestionAnsweredView>> AnswerQuestion(Uri api, string run, string node, AnswerQuestionBodyView body, CancellationToken cancellationToken) =>
        Call<QuestionAnsweredView>(
            api,
            HttpMethod.Post,
            $"/sindri/workflow-runs/{Uri.EscapeDataString(run)}/nodes/{Uri.EscapeDataString(node)}/answer",
            cancellationToken,
            new CallOptions(Content: Payload.From(body, Json)));
}

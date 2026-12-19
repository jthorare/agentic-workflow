using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Triage;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>The test version of <see cref="ITriageAnswerPort"/> (Boards PR 7): a test run answers no question.</summary>
/// <param name="live">The live port.</param>
internal sealed class FencedTriageAnswer(ITriageAnswerPort live) : ITriageAnswerPort
{
    public ValueTask<Result<TriageAnswered>> Answer(WorkflowRunId run, TriageAnswerAsk answer, CancellationToken cancellationToken)
    {
        if (!GraphTestRecorder.Active)
        {
            return live.Answer(run, answer, cancellationToken);
        }

        ArgumentNullException.ThrowIfNull(answer);
        GraphTestRecorder.Record($"would have: answer question '{answer.Key}' with '{answer.Choice ?? answer.Text}' (a high-risk question is held instead)");
        return ValueTask.FromResult<Result<TriageAnswered>>(new TriageAnswered(TriageOutcome.Answered, TriageRisk.Low, answer.Choice ?? answer.Text));
    }
}

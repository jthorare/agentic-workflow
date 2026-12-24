using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// Where a 'triage_answer' node answers a question for the owner (Boards PR 7, REQ-11). The live port decides by what Sindri recorded, never by the node's config: the run, the owner's activation of its
/// revision and the question's stored risk. The config can't grant it anything.
/// </summary>
public interface ITriageAnswerPort
{
    /// <summary>Answers one question, or holds it.</summary>
    /// <param name="run">The triage run the node belongs to.</param>
    /// <param name="answer">The question's key and the answer.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>
    /// What was done; SND-AUTH-002 when the run is not a live run of the owner-activated 'inbox-triage' workflow's active revision, SND-TRIAGE-004 for an unknown key,
    /// SND-TRIAGE-002 for a question answered already. A high-risk question is not an error: the outcome is <see cref="TriageOutcome.Held"/>.
    /// </returns>
    public ValueTask<Result<TriageAnswered>> Answer(WorkflowRunId run, TriageAnswerAsk answer, CancellationToken cancellationToken);
}

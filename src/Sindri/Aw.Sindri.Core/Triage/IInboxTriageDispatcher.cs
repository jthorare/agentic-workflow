using Aw.Kernel;
using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Core.Triage;

/// <summary>
/// Hands a question that was just posted to the owner-activated 'inbox-triage' workflow (Boards PR 7, REQ-11). It runs after the question is in the ledger, so a failure here never loses the question: the
/// owner still sees it. The start is idempotent: the run's number comes from the question's key, so asking twice starts one run.
/// </summary>
public interface IInboxTriageDispatcher
{
    /// <summary>Starts the triage of one question when it is low-risk and the owner activated the workflow.</summary>
    /// <param name="question">The question as the ledger holds it.</param>
    /// <param name="cancellationToken">Cancels the start and the waits between tries.</param>
    /// <returns>What happened; an error only after the bounded tries ran out (the owner's own queue is unchanged).</returns>
    public ValueTask<Result<TriageDispatch>> Dispatch(WorkflowQuestionPayload question, CancellationToken cancellationToken);
}

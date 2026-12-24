using Aw.Kernel;
using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Core.Triage;

/// <summary>
/// Hands a question that was just posted to the owner-activated 'inbox-triage' workflow (Boards PR 7, REQ-11). It runs after the question is in the ledger, so a failure here never loses the question: the
/// owner still sees it. The start is idempotent: the run's number comes from the question's key and the attempt, so asking twice starts one run. The waits between tries happen here, and
/// <see cref="IInboxTriageScheduler"/> keeps them off the request that posted the question.
/// </summary>
public interface IInboxTriageDispatcher
{
    /// <summary>Starts the triage of one question when the owner activated the workflow and the stored row lets triage answer it. It waits for the row to appear, then tries the start up to three times.</summary>
    /// <param name="question">The question as the ledger holds it.</param>
    /// <param name="attempt">The triage attempt, from 1; an owner reopen is the next one.</param>
    /// <param name="cancellationToken">Cancels the start and the waits between tries.</param>
    /// <returns>What happened; an error only after the bounded tries ran out (the owner's own queue is unchanged).</returns>
    public ValueTask<Result<TriageDispatch>> Dispatch(WorkflowQuestionPayload question, int attempt, CancellationToken cancellationToken);
}

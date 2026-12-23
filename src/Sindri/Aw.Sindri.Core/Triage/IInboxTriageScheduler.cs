using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Core.Triage;

/// <summary>Queues the triage of a question to run off the request that posted or reopened it (Boards PR 7): the caller returns at once and the dispatcher's waits and tries happen on the host's own loop.</summary>
public interface IInboxTriageScheduler
{
    /// <summary>Queues one dispatch. A queue lost to a restart leaves the question with the owner, and an owner reopen queues it again.</summary>
    /// <param name="question">The question as the ledger holds it.</param>
    /// <param name="attempt">The triage attempt, from 1.</param>
    public void Schedule(WorkflowQuestionPayload question, int attempt);
}

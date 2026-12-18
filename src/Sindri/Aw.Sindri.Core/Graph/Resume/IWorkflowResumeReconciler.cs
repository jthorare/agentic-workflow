using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Resume;

/// <summary>
/// Reconciles persisted 'workflow.resume.requested' intents that have neither 'workflow.answered' nor 'workflow.resume.stopped' (issue 5252):
/// after a crash between recording and delivery (or before recording 'workflow.answered'), resumes each healthy waiting workflow once and settles any tripped guard cleanly.
/// </summary>
public interface IWorkflowResumeReconciler
{
    /// <summary>Runs one reconciliation pass over unsettled resume intents in ledger order.</summary>
    /// <param name="cancellationToken">Cancels the pass.</param>
    /// <returns>How many intents were resumed, settled from prior delivery, stopped on a guard, or deferred.</returns>
    public ValueTask<Result<WorkflowResumeReconcileSummary>> Reconcile(CancellationToken cancellationToken);
}

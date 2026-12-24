namespace Aw.Sindri.Core.Graph.Resume;

/// <summary>Counts from one <see cref="IWorkflowResumeReconciler.Reconcile"/> pass.</summary>
/// <param name="Resumed">Pending intents delivered to their waiting workflow and settled as 'workflow.answered'.</param>
/// <param name="AlreadyDelivered">Pending intents whose pre-crash delivery had already succeeded and were settled as 'workflow.answered' without a second delivery.</param>
/// <param name="Stopped">Pending intents stopped cleanly as 'workflow.resume.stopped' because a guard tripped before delivery.</param>
/// <param name="Deferred">Pending intents left for the next pass (in-flight in this process or engine temporarily unavailable).</param>
public sealed record WorkflowResumeReconcileSummary(int Resumed, int AlreadyDelivered, int Stopped, int Deferred);

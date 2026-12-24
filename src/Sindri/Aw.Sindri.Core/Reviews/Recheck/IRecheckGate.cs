using Aw.Kernel;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Core.Reviews.Recheck;

/// <summary>
/// The fence around the one decision writer's append (issue 5222, PR 14, TP-39): only the current generation's token, a target
/// that held still and an unchanged, not hands-off card may record; the step's holds are merged into the decision first.
/// </summary>
public interface IRecheckGate
{
    /// <summary>Checks the fence and, when it passes, appends through <paramref name="decisions"/>.</summary>
    /// <param name="guard">The read's guard.</param>
    /// <param name="after">The target after the last page.</param>
    /// <param name="decision">The decision made from the read.</param>
    /// <param name="decisions">The one decision writer's record.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>The append, or SND-RECHECK-001..004 when nothing was recorded.</returns>
    public ValueTask<Result<RecheckAppend>> Append(RecheckGuard guard, TargetSnapshot after, ReadinessDecision decision, IReadinessDecisions decisions, CancellationToken cancellationToken);
}

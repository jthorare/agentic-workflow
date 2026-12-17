using Aw.Kernel;
using Aw.Sindri.Core.Reviews.Readiness;
using Aw.Sindri.Core.Reviews.Recheck;

namespace Aw.Sindri.Features.Recheck;

/// <summary>The recheck gate over the durable slot and the committed card record (issue 5222, PR 14, TP-39).</summary>
internal sealed class RecheckGate(IRecheckSlots slots, IRecheckCards cards) : IRecheckGate
{
    public ValueTask<Result<RecheckAppend>> Append(RecheckGuard guard, TargetSnapshot after, ReadinessDecision decision, IReadinessDecisions decisions, CancellationToken cancellationToken) =>
        throw new NotSupportedException($"red: fence the append over {slots} and {cards}");
}

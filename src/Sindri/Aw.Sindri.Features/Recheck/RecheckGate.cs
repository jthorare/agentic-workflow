using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Reviews.Readiness;
using Aw.Sindri.Core.Reviews.Recheck;

namespace Aw.Sindri.Features.Recheck;

/// <summary>
/// The recheck gate over the durable slot and the committed card record (issue 5222, PR 14, TP-39). It claims the generation
/// in the slot before it appends, so two writers holding one token never both record; the append itself is idempotent per
/// input digest, so a worker that crashes after the claim and records again on restart adds nothing.
/// </summary>
internal sealed class RecheckGate(IRecheckSlots slots, IRecheckCards cards) : IRecheckGate
{
    public async ValueTask<Result<RecheckAppend>> Append(RecheckGuard guard, TargetSnapshot after, ReadinessDecision decision, IReadinessDecisions decisions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(guard);
        ArgumentNullException.ThrowIfNull(decision);
        ArgumentNullException.ThrowIfNull(decisions);
        var read = await slots.Read(guard.Fence.Key, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var slot = read.Value;
        var step = RecheckFencing.Finish(slot, guard.Fence, guard.Before, after);
        var refused = await Refusal(slot, step, guard, cancellationToken).ConfigureAwait(false);
        if (refused is not null)
        {
            return refused;
        }

        var claimed = await slots.Replace(slot, step.Slot, cancellationToken).ConfigureAwait(false);
        if (claimed.IsError || !claimed.Value)
        {
            return claimed.IsError ? claimed.Error : SindriErrors.RecheckSlotRace.With(guard.Fence.Key.Value);
        }

        var merged = Merge(decision, step.Holds);
        var recorded = await decisions.Append(merged, cancellationToken).ConfigureAwait(false);
        return new RecheckAppend(merged, recorded.IsSuccess && recorded.Value, step);
    }

    // why: every refusal records nothing; a moved target stores the fresh read and a changed card invalidates the key's tokens
    private async ValueTask<Error?> Refusal(RecheckSlot slot, RecheckStep step, RecheckGuard guard, CancellationToken cancellationToken)
    {
        if (step.Outcome == RecheckOutcome.Stale)
        {
            return SindriErrors.RecheckStale.With(guard.Fence.Key.Value);
        }

        if (step.Outcome == RecheckOutcome.Discarded)
        {
            return await Store(slot, step.Slot, SindriErrors.RecheckTargetMoved.With(guard.Fence.Key.Value), cancellationToken).ConfigureAwait(false);
        }

        var card = await CardChange(guard.Card, cancellationToken).ConfigureAwait(false);
        return card is null ? null : await Store(slot, RecheckFencing.Invalidate(slot), card, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Error?> CardChange(RecheckCardBinding? binding, CancellationToken cancellationToken)
    {
        if (binding is null)
        {
            return null;
        }

        var row = await cards.Read(binding.Card, cancellationToken).ConfigureAwait(false);
        if (row.IsError)
        {
            return row.Error;
        }

        return row.Value switch
        {
            null => SindriErrors.RecheckCardChanged.With($"{binding.Card.Value} is gone"),
            { HandsOff: true } => SindriErrors.RecheckCardChanged.With($"{binding.Card.Value} is hands-off"),
            { Version: var v } when v != binding.Version => SindriErrors.RecheckCardChanged.With(string.Create(CultureInfo.InvariantCulture, $"{binding.Card.Value} moved from version {binding.Version} to {v}")),
            _ => null,
        };
    }

    private async ValueTask<Error> Store(RecheckSlot expected, RecheckSlot next, Error error, CancellationToken cancellationToken)
    {
        var stored = await slots.Replace(expected, next, cancellationToken).ConfigureAwait(false);
        return stored.IsError ? stored.Error : error;
    }

    private static ReadinessDecision Merge(ReadinessDecision decision, IReadOnlyList<ReadinessHold> holds) =>
        holds.Count == 0
            ? decision
            : decision with { Ready = false, Holds = [.. decision.Holds.Concat(holds).OrderBy(h => h.Code, StringComparer.Ordinal)] };
}

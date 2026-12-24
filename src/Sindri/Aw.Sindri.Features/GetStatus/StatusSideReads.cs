using Aw.Sindri.Core.Health;
using Aw.Sindri.Core.Scheduling;

namespace Aw.Sindri.Features.GetStatus;

/// <summary>What the status reads when the host has it: the schedules the scheduler runs now, and the self-heal drafts folder (#5152).</summary>
/// <param name="live">What the scheduler runs; none before it first publishes and on a host with no scheduler.</param>
/// <param name="selfHeal">The self-heal drafts; none on a host that registers no drafts folder.</param>
internal sealed class StatusSideReads(LiveSchedule? live = null, ISelfHealDrafts? selfHeal = null)
{
    /// <summary>What the scheduler runs, or null.</summary>
    internal LiveSchedule? Live { get; } = live;

    /// <summary>The self-heal drafts when there is something to say: at least one draft, or a folder that can't be listed; null otherwise. A draft is not a health problem: the failure it records already is one, or is over.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The drafts, or null.</returns>
    internal async ValueTask<SelfHealDraftsStatus?> SelfHeal(CancellationToken cancellationToken)
    {
        if (selfHeal is null)
        {
            return null;
        }

        var drafts = await selfHeal.Status(cancellationToken).ConfigureAwait(false);
        return drafts.Count > 0 || drafts.Unreadable ? drafts : null;
    }
}

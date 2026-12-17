using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Features.LaneRecycle;

/// <summary>
/// Waits until the lane's Claude is not in a turn, so no key is typed into one: Claude Code queues a /clear typed mid-turn and runs it
/// when the turn ends, long after the recycle stopped looking (#5400). The status comes from Claude Code's sessions record; a record
/// with no status (an older Claude Code) counts as no turn.
/// </summary>
internal static class LaneTurn
{
    internal static readonly TimeSpan Limit = TimeSpan.FromMinutes(30);
    internal const string LimitText = "30 min";
    private static readonly TimeSpan _poll = TimeSpan.FromSeconds(2);
    private const string Busy = "busy";
    private const string DialogOpen = "waiting";

    internal static bool IsRunning(string? status) => string.Equals(status, Busy, StringComparison.Ordinal);

    // True when a turn was running and ended, false when none was; AW-META-021 when it outlasts the limit or a dialog is open (it may be a turn's own question).
    internal static async ValueTask<Result<bool>> End(RecyclePlan plan, ILaneSessions sessions, IDelay delay, TimeProvider clock, CancellationToken cancellationToken)
    {
        var deadline = clock.GetUtcNow() + Limit;
        var waited = false;
        while (true)
        {
            var status = await sessions.Status(plan.Session, cancellationToken).ConfigureAwait(false);
            if (status.IsError)
            {
                return status.Error;
            }

            if (string.Equals(status.Value, DialogOpen, StringComparison.Ordinal))
            {
                return MetaErrors.RecycleRefused.With($"lane {plan.Lane}'s Claude has a dialog open; nothing was typed. Answer or close it in the pane (tmux -L {plan.Team} attach -t '={plan.Session}'), then run it again: {plan.Command}");
            }

            if (!IsRunning(status.Value))
            {
                return waited;
            }

            if (clock.GetUtcNow() >= deadline)
            {
                return MetaErrors.RecycleRefused.With($"lane {plan.Lane}'s turn did not end within {LimitText}; nothing was typed. Run it again once the lane is at a safe point: {plan.Command}");
            }

            waited = true;
            await delay.Wait(_poll, cancellationToken).ConfigureAwait(false);
        }
    }
}

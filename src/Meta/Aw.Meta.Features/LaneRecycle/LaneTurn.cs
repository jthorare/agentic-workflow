using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Ids;
using Aw.Meta.Core.Lanes;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Features.LaneRecycle;

/// <summary>
/// Waits until the lane's Claude is not in a turn, so no key is typed into one: Claude Code queues a /clear typed mid-turn and runs it
/// when the turn ends, long after the recycle stopped looking (#5400). The status comes from Claude Code's sessions record. A record
/// with no status (an older Claude Code) counts as no turn; a read that fails or finds no Claude says nothing, so the wait goes on.
/// </summary>
internal static class LaneTurn
{
    internal static readonly TimeSpan Limit = TimeSpan.FromMinutes(30);
    internal const string LimitText = "30 min";
    private static readonly TimeSpan _poll = TimeSpan.FromSeconds(2);
    private const string Busy = "busy";
    private const string DialogOpen = "waiting";

    // Whether a turn may be running: Claude Code says one is, or it can't be asked right now. That time does not count against a typed line, which waits in Claude Code's queue.
    internal static bool MayRun(Result<LaneClaude?> read) => read.IsError || Is(read, Busy);

    // The session the lane's Claude runs once it is at its prompt; AW-META-021 when that takes longer than the limit or a dialog is open (it may be a turn's own question).
    // After a turn, or a read that failed, it must be at its prompt in two polls in a row: Claude Code may show "idle" for a moment before it runs a /clear from its queue.
    internal static async ValueTask<Result<SessionId>> End(RecyclePlan plan, ILaneSessions sessions, IDelay delay, TimeProvider clock, CancellationToken cancellationToken)
    {
        var deadline = clock.GetUtcNow() + Limit;
        var settled = true;
        while (true)
        {
            var read = await sessions.Read(plan.Session, cancellationToken).ConfigureAwait(false);
            if (Is(read, DialogOpen))
            {
                return MetaErrors.RecycleRefused.With($"lane {plan.Lane}'s Claude has a dialog open; nothing was typed. Answer or close it in the pane (tmux -L {plan.Team} attach -t '={plan.Session}'), then run it again: {plan.Command}");
            }

            var atPrompt = AtPrompt(read);
            if (settled && atPrompt is { } session)
            {
                return session;
            }

            if (atPrompt is null && clock.GetUtcNow() >= deadline)
            {
                return Outlasted(plan, read);
            }

            settled = atPrompt is not null;
            await delay.Wait(_poll, cancellationToken).ConfigureAwait(false);
        }
    }

    private static bool Is(Result<LaneClaude?> read, string status) => read.IsSuccess && string.Equals(read.Value?.Status, status, StringComparison.Ordinal);

    private static SessionId? AtPrompt(Result<LaneClaude?> read) => read.IsSuccess && !Is(read, Busy) ? read.Value?.Session : null;

    private static Error Outlasted(RecyclePlan plan, Result<LaneClaude?> read)
    {
        var why = read.IsError
            ? $"lane {plan.Lane}'s Claude can't be read ({read.Error.Message}), so nothing shows whether its turn ended within {LimitText}"
            : read.Value is null
                ? $"no Claude was found under tmux session {plan.Session} at the end of {LimitText}"
                : $"lane {plan.Lane}'s turn did not end within {LimitText}";
        return MetaErrors.RecycleRefused.With($"{why}; nothing was typed. Run it again once the lane is at a safe point: {plan.Command}");
    }
}

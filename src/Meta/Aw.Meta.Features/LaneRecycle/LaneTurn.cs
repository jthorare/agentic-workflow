using System.Globalization;
using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Ids;
using Aw.Meta.Core.Lanes;

namespace Aw.Meta.Features.LaneRecycle;

/// <summary>
/// Waits until the lane's Claude is not in a turn, so no key is typed into one: Claude Code queues a /clear typed mid-turn and runs it
/// when the turn ends, long after the recycle stopped looking (#5400). The status comes from Claude Code's sessions record. A record
/// with no status (an older Claude Code) counts as no turn; a read that fails or finds no Claude says nothing, so the wait goes on.
/// A lane whose turn ended with background agents still running stays "busy" in that record for as long as they run (#5491): its screen
/// decides then, by the wait line right above an empty input box.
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

    // The same after `typed` was typed, with the screen asked when the record says busy: a lane that waits for its background agents at its prompt runs no turn, so a typed
    // line is not in a queue. A box that still holds the typed line (its Enter was lost) is that lane too.
    internal static async ValueTask<bool> MayRun(Result<LaneClaude?> read, PaneSubmitter pane, (string Session, string Typed) lane, CancellationToken cancellationToken) =>
        MayRun(read) && (read.IsError || await pane.BackgroundWait(lane.Session, lane.Typed, cancellationToken).ConfigureAwait(false) is null);

    // The session the lane's Claude runs once it is at its prompt; AW-META-021 when that takes longer than the limit or a dialog is open (it may be a turn's own question).
    // After a turn, or a read that failed, it must be at its prompt in two polls in a row: Claude Code may show "idle" for a moment before it runs a /clear from its queue.
    // A busy lane that waits for background agents must show that wait in two polls in a row too, whatever came before: an agent that ends starts a turn.
    // For the same reason a wait followed by "idle" needs a second idle poll: that is the moment the last agent ended.
    internal static async ValueTask<Result<SessionId>> End(RecyclePlan plan, LaneLook look, BackgroundAgents agents, CancellationToken cancellationToken)
    {
        var deadline = look.Clock.GetUtcNow() + Limit;
        var settled = true;
        var waited = false;
        while (true)
        {
            var seen = await Look(plan, look, cancellationToken).ConfigureAwait(false);
            if (Is(seen.Read, DialogOpen))
            {
                return MetaErrors.RecycleRefused.With($"lane {plan.Lane}'s Claude has a dialog open; nothing was typed. Answer or close it in the pane (tmux -L {plan.Team} attach -t '={plan.Session}'), then run it again: {plan.Command}");
            }

            var atPrompt = seen.AtPrompt;
            if ((seen.Waits is null ? settled : waited) && atPrompt is { } session)
            {
                return seen.Waits is { } running && agents == BackgroundAgents.End ? WouldEnd(plan, running) : session;
            }

            // On every poll that doesn't return: a lane that flips between the wait and idle is at its prompt each time and settles on neither.
            if (look.Clock.GetUtcNow() >= deadline)
            {
                return Outlasted(plan, seen);
            }

            settled = seen.Settles;
            waited = seen.Waits is not null;
            await look.Delay.Wait(_poll, cancellationToken).ConfigureAwait(false);
        }
    }

    // One poll: the record, and for a busy lane how many background agents its screen says it waits for (null: none shown).
    private readonly record struct Seen(Result<LaneClaude?> Read, int? Waits)
    {
        internal SessionId? AtPrompt => Waits is null ? LaneTurn.AtPrompt(Read) : Read.Value?.Session;

        // At its prompt with no wait shown: the first of the two polls a lane needs after a turn. A wait is no such poll.
        internal bool Settles => Waits is null && LaneTurn.AtPrompt(Read) is not null;
    }

    private static async ValueTask<Seen> Look(RecyclePlan plan, LaneLook look, CancellationToken cancellationToken)
    {
        var read = await look.Sessions.Read(plan.Session, cancellationToken).ConfigureAwait(false);
        return new Seen(read, Is(read, Busy) ? await look.Pane.BackgroundWait(plan.Session, cancellationToken).ConfigureAwait(false) : null);
    }

    private static bool Is(Result<LaneClaude?> read, string status) => read.IsSuccess && string.Equals(read.Value?.Status, status, StringComparison.Ordinal);

    private static SessionId? AtPrompt(Result<LaneClaude?> read) => read.IsSuccess && !Is(read, Busy) ? read.Value?.Session : null;

    private static Error WouldEnd(RecyclePlan plan, int running) =>
        MetaErrors.RecycleRefused.With(string.Create(CultureInfo.InvariantCulture, $"lane {plan.Lane}'s Claude is at its prompt and waits for {running} background agent{(running == 1 ? string.Empty : "s")}: the lane moves to {plan.SwitchTo}, and the /exit that does it would end them and lose their work; nothing was typed. Run it again once they have finished: {plan.Command}"));

    private static Error Outlasted(RecyclePlan plan, Seen seen)
    {
        var read = seen.Read;
        var why = read.IsError
            ? $"lane {plan.Lane}'s Claude can't be read ({read.Error.Message}), so nothing shows whether its turn ended within {LimitText}"
            : read.Value is null
                ? $"no Claude was found under tmux session {plan.Session} at the end of {LimitText}"
                : seen.AtPrompt is not null
                    ? $"lane {plan.Lane}'s Claude was not at its prompt in two checks in a row within {LimitText}"
                    : $"lane {plan.Lane}'s turn did not end within {LimitText}";
        return MetaErrors.RecycleRefused.With($"{why}; nothing was typed. Run it again once the lane is at a safe point: {plan.Command}");
    }
}

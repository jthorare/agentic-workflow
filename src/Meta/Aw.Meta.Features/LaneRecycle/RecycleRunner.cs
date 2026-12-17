using System.Globalization;
using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Ids;
using Aw.Meta.Core.Logs;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Features.LaneRecycle;

/// <summary>
/// Waits for a running turn to end, types /clear into the lane's pane, waits for Claude Code to report a new session id (that id, not the pane text, decides the clear went through, so a failed submit check alone ends the run only when no id shows up), records it in lane-sessions (so a relaunch resumes the
/// new session, not the huge old one), types the line that continues from the digest and logs a note. If the new id never shows up nothing more is sent, and the error names the command to run again.
/// A /clear that already went through (queued by an earlier run, or landed during the wait) is not typed again.
/// </summary>
/// <param name="pane">Types into the lane's tmux session and checks the line was submitted.</param>
/// <param name="sessions">The session the lane's Claude runs now.</param>
/// <param name="files">The lane records.</param>
/// <param name="log">The running log.</param>
/// <param name="delay">Waits between polls for the new session id.</param>
/// <param name="clock">The current time.</param>
/// <param name="settler">Settles the lane's request for this recycle in the inbox.</param>
internal sealed class RecycleRunner(PaneSubmitter pane, ILaneSessions sessions, ILaneFiles files, IRunningLog log, IDelay delay, TimeProvider clock, RecycleSettler settler)
{
    internal const string ClearLine = "/clear";

    internal static readonly TimeSpan Wait = TimeSpan.FromSeconds(180);
    private const string WaitSeconds = "180";
    internal static readonly TimeSpan Poll = TimeSpan.FromSeconds(2);

    internal const string TurnStep = $"wait up to {LaneTurn.LimitText} for a running turn to end (no key goes into a turn; an open dialog ends the run)";

    internal static IReadOnlyList<string> Steps(RecyclePlan plan) =>
    [
        $"check tmux session {plan.Session} is at least {PaneSubmitter.MinPaneWidth} columns wide",
        TurnStep,
        .. plan.AlreadyCleared ? (string[])[$"no {ClearLine}: the lane is already cleared (lane-sessions/{plan.Lane} holds the old id {plan.OldSession.Value})"] : ClearSteps(plan),
        $"record the new id in lane-sessions/{plan.Lane}",
        $"type \"{plan.ContinueLine}\" + Enter (and check it was submitted)",
        "log a note to the running log",
    ];

    private static string[] ClearSteps(RecyclePlan plan) =>
    [
        $"type {ClearLine} + Enter into tmux session {plan.Session} (the new session id, not the pane text, decides the clear went through)",
        $"wait up to {WaitSeconds} s for the lane's Claude to report a session id other than {plan.OldSession.Value} (~/.claude/sessions)",
    ];

    internal async ValueTask<Result<LaneRecycleResponse>> Run(RecyclePlan plan, CancellationToken cancellationToken)
    {
        var started = clock.GetUtcNow();
        var narrow = await pane.CheckWidth(plan.Session, cancellationToken).ConfigureAwait(false);
        if (narrow.IsError)
        {
            return narrow.Error;
        }

        var turn = await LaneTurn.End(plan, sessions, delay, clock, cancellationToken).ConfigureAwait(false);
        if (turn.IsError)
        {
            return turn.Error;
        }

        var fresh = await Fresh(plan, landed: turn.Value || plan.AlreadyCleared, cancellationToken).ConfigureAwait(false);
        if (fresh.IsError)
        {
            return fresh.Error;
        }

        var newSession = fresh.Value;
        var recorded = await files.RecordSession(plan.Lane, SessionId.From(newSession), clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (recorded.IsError)
        {
            return recorded.Error with { Message = $"{recorded.Error.Message}; {StillOld(plan)}" };
        }

        // The id is recorded, so the recycle worked; a continue line the pane check misreads is a warning, not a failure.
        var continued = await pane.Submit(plan.Session, plan.ContinueLine, cancellationToken).ConfigureAwait(false);
        var outcome = await Settle(plan, started, continued.IsError ? ContinueWarning(newSession) : null, cancellationToken).ConfigureAwait(false);
        return await LogRecycle(plan, newSession, outcome, cancellationToken).ConfigureAwait(false);
    }

    // The lane's new session id. When a /clear may have landed already (it waited for a turn, or the guard saw one), the live id is read first: a different one is the new session, and typing /clear again would be a second clear.
    private async ValueTask<Result<string>> Fresh(RecyclePlan plan, bool landed, CancellationToken cancellationToken)
    {
        if (landed)
        {
            var live = await sessions.Current(plan.Session, cancellationToken).ConfigureAwait(false);
            if (live.IsError)
            {
                return live.Error;
            }

            if (live.Value is { } current && !IsOld(plan, current))
            {
                return current.Value;
            }
        }

        return await Clear(plan, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<string>> Clear(RecyclePlan plan, CancellationToken cancellationToken)
    {
        var cleared = await pane.Submit(plan.Session, ClearLine, cancellationToken, exact: true).ConfigureAwait(false);
        if (cleared.IsError && !IsInputBoxMisread(cleared.Error))
        {
            // A tmux failure or a vanished pane: nothing was typed, so there is no new id to wait for.
            return cleared.Error;
        }

        var fresh = await NewSession(plan, cancellationToken).ConfigureAwait(false);
        if (fresh.IsError)
        {
            return fresh.Error;
        }

        if (fresh.Value is { } newSession)
        {
            return newSession;
        }

        // The new session id decides whether /clear went through; a failed submit check only matters when no id shows up.
        return cleared.IsError ? cleared.Error with { Message = $"{cleared.Error.Message}; {StillOld(plan)}" } : TimedOut(plan);
    }

    private static bool IsOld(RecyclePlan plan, SessionId id) => string.Equals(id.Value, plan.OldSession.Value, StringComparison.Ordinal);

    // What lane-sessions holds after a give-up, and the one command that puts it right: run again, it records the live id and continues.
    private static string StillOld(RecyclePlan plan) =>
        $"lane-sessions/{plan.Lane} still holds {plan.OldSession.Value}, the old session once the {ClearLine} goes through: a relaunch of the lane would open it. Run it again: {plan.Command} (it records the lane's live session id and sends the continue line)";

    private readonly record struct Outcome(string? ContinueWarning, string? SettleWarning, IReadOnlyList<string> Settled);

    // Settling is cleanup: the lane is already cleared and resumed, so a failure here must not fail the recycle (a retry would clear it twice).
    private async ValueTask<Outcome> Settle(RecyclePlan plan, DateTimeOffset started, string? continueWarning, CancellationToken cancellationToken)
    {
        var settled = await settler.Settle(plan, started, cancellationToken).ConfigureAwait(false);
        return settled.IsError
            ? new Outcome(continueWarning, $"the recycle worked but settling the lane's request failed: {settled.Error.Code}: {settled.Error.Message}; dismiss it with aw-meta inbox-dismiss", [])
            : new Outcome(continueWarning, SettleWarning: null, settled.Value);
    }

    private static string ContinueWarning(string newSession) =>
        $"new session {newSession} recorded; the continue line was typed but the pane check misread it: look at the pane before resending";

    private static bool IsInputBoxMisread(Error error) => error.Message.Contains("still in the input box", StringComparison.Ordinal);

    private async ValueTask<Result<LaneRecycleResponse>> LogRecycle(RecyclePlan plan, string newSession, Outcome outcome, CancellationToken cancellationToken)
    {
        var size = plan.OldTokens is { } tokens ? (tokens / 1000).ToString(CultureInfo.InvariantCulture) + "k" : "unknown";
        var settled = outcome.Settled;
        var warning = outcome.ContinueWarning is null ? outcome.SettleWarning : outcome.SettleWarning is null ? outcome.ContinueWarning : $"{outcome.ContinueWarning}; {outcome.SettleWarning}";
        var misread = outcome.ContinueWarning is null ? string.Empty : " (the continue line's pane check misread it; check the pane)";
        var note = LogLine.Event(LogKind.Note, clock.GetUtcNow(), $"recycled lane {plan.Lane}: session {plan.OldSession.Value} -> {newSession} (recorded in lane-sessions), context {size} tokens, digest {plan.Digest}{misread}{(settled.Count == 0 ? string.Empty : $", settled requests {string.Join(", ", settled)}")}");
        var logged = await log.Append(note, cancellationToken).ConfigureAwait(false);
        return logged.IsError ? logged.Error : new LaneRecycleResponse(plan.Lane, DryRun: false, plan.OldSession.Value, newSession, plan.OldTokens, plan.Digest, Steps(plan), warning, SettledMessages: settled.Count == 0 ? null : settled);
    }

    private static Error TimedOut(RecyclePlan plan) =>
        MetaErrors.RecycleTimedOut.With($"lane {plan.Lane} did not report a new session id within {WaitSeconds} s of {ClearLine} (time in a running turn not counted); nothing more was sent. {StillOld(plan)}");

    // Polls the lane's Claude until it reports a session id other than the old one; null when the time runs out. A turn that started under the /clear
    // holds it in Claude Code's queue, so the time starts again while one runs, for at most LaneTurn.Limit.
    private async ValueTask<Result<string?>> NewSession(RecyclePlan plan, CancellationToken cancellationToken)
    {
        var deadline = clock.GetUtcNow() + Wait;
        var last = clock.GetUtcNow() + LaneTurn.Limit;
        while (true)
        {
            var found = await sessions.Current(plan.Session, cancellationToken).ConfigureAwait(false);
            if (found.IsError)
            {
                return found.Error;
            }

            if (found.Value is { } current && !IsOld(plan, current))
            {
                return current.Value;
            }

            var status = await sessions.Status(plan.Session, cancellationToken).ConfigureAwait(false);
            var now = clock.GetUtcNow();
            if (status.IsSuccess && LaneTurn.IsRunning(status.Value) && now < last)
            {
                deadline = now + Wait;
            }

            if (now >= deadline)
            {
                return Results.Success<string?>(value: null);
            }

            await delay.Wait(Poll, cancellationToken).ConfigureAwait(false);
        }
    }
}

using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What a run that is held up says (<see cref="BoardRunFormatting"/>, continued): its step waits for the card's agent, or its test run for a lock.</summary>
internal static partial class BoardRunFormatting
{
    // why: the sentence of a seat wait is the step's own, so the app words nothing there
    private static string? FormatHeldText(BoardCardRunSummaryView run, string step, string wf, DateTimeOffset now)
    {
        if (run.SeatWait is { } seat)
        {
            var label = $"⏳ {BoardText.Clean(seat.Reason)}";
            var waited = FormatElapsed(seat.Since, now);
            return waited.Length > 0 ? $"{label} · {waited}" : label;
        }

        return run.LockWait is { } wait ? FormatQueuedText(wait, step, wf, now) : null;
    }

    // what the tooltip says instead of the run's status
    private static string? HeldStatus(BoardCardRunSummaryView run, DateTimeOffset now)
    {
        if (run.SeatWait is { } seat)
        {
            return $"{BoardText.Clean(seat.Reason)} {FormatElapsed(seat.Since, now)}".TrimEnd();
        }

        return run.LockWait is { } wait ? $"{LockWaitLabel(wait)} {FormatElapsed(wait.Since, now)}".TrimEnd() : null;
    }

    private static string FormatQueuedText(BoardCardLockWaitView wait, string step, string wf, DateTimeOffset now)
    {
        var target = step.Length > 0 ? step : wf;   // the step, as the running line names it
        var queued = FormatElapsed(wait.Since, now);
        var label = $"⏳ {LockWaitLabel(wait)}";
        return queued.Length > 0 ? $"{label} · {queued} · {target}" : $"{label} · {target}";
    }

    private static string LockWaitLabel(BoardCardLockWaitView wait) =>
        string.Equals(wait.Lock, "heavy-job", StringComparison.Ordinal) ? "Queued for a heavy-job slot" : "Queued for the QA stack";
}

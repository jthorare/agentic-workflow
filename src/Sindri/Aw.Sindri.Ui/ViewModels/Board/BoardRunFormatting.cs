using System.Globalization;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Pure formatting and step-strip projection helpers for <see cref="BoardCardViewModel"/>'s workflow run progress.</summary>
internal static class BoardRunFormatting
{
    private const int DefaultStaleAfterSeconds = 120;

    internal static TimeSpan StaleThreshold(BoardCardRunSummaryView? run) =>
        TimeSpan.FromSeconds(run is { StaleAfterSeconds: > 0 } ? run.StaleAfterSeconds.Value : DefaultStaleAfterSeconds);

    internal static TimeSpan? ActivityAge(BoardCardRunSummaryView? run, DateTimeOffset now)
    {
        if (run is not { LastActivityAt: { } at } || at == default)
        {
            return null;
        }

        var diff = now - at;
        return diff < TimeSpan.Zero ? TimeSpan.Zero : diff;
    }

    internal static string ActiveStepLabel(BoardCardRunSummaryView run) =>
        BoardText.Clean(run.CurrentStepTitle) is { Length: > 0 } title ? title
        : BoardText.Clean(run.CurrentStepId);

    internal static string FormatElapsed(DateTimeOffset? startedAt, DateTimeOffset now)
    {
        if (startedAt is not { } start || start == default)
        {
            return string.Empty;
        }

        var elapsed = now - start;
        return elapsed.TotalSeconds >= 1 ? FormatCompactDuration(elapsed) : string.Empty;
    }

    internal static string FormatActivityText(TimeSpan? age, bool active, bool waiting, bool stale)
    {
        if (!active || age is not { } value)
        {
            return string.Empty;
        }

        if (stale)
        {
            return $"⚠ quiet {FormatCompactDuration(value)}";
        }

        if (waiting)
        {
            return value.TotalSeconds < 1 ? "waiting just now" : $"waiting {FormatCompactDuration(value)}";
        }

        return value.TotalSeconds < 1 ? "active just now" : $"active {FormatCompactDuration(value)} ago";
    }

    internal static string FormatChipActivityCue(TimeSpan? age, bool stale)
    {
        if (age is not { } value)
        {
            return string.Empty;
        }

        if (stale)
        {
            return $"quiet {FormatCompactDuration(value)}";
        }

        return value.TotalSeconds < 1 ? "active just now" : $"active {FormatCompactDuration(value)} ago";
    }

    internal static string FormatRunningText(BoardCardRunSummaryView run, string wf, DateTimeOffset now, bool stale)
    {
        var step = ActiveStepLabel(run);
        if (run.LockWait is { } wait)
        {
            return FormatQueuedText(wait, step, wf, now);
        }

        var elapsed = FormatElapsed(run.CurrentStepStartedAt ?? run.StartedAt, now);
        var activity = FormatChipActivityCue(ActivityAge(run, now), stale);
        if (step.Length == 0 && elapsed.Length == 0 && activity.Length == 0)
        {
            return $"⚡ Running {wf}…";
        }

        var target = step.Length > 0 ? step : wf;
        var glyph = stale ? "⚠" : "⚡";
        var parts = new List<string>(3) { $"{glyph} Running {target}" };
        if (elapsed.Length > 0)
        {
            parts.Add(elapsed);
        }

        if (activity.Length > 0)
        {
            parts.Add(activity);
        }

        return string.Join(" · ", parts);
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

    internal static string FormatWaitingText(BoardCardRunSummaryView run, string wf, DateTimeOffset now)
    {
        var step = ActiveStepLabel(run);
        if (step.Length == 0)
        {
            return $"⏳ Needs you · {wf}";
        }

        var elapsed = FormatElapsed(run.CurrentStepStartedAt ?? run.StartedAt, now);
        return elapsed.Length > 0 ? $"⏳ Needs you · {step} · {elapsed}" : $"⏳ Needs you · {step}";
    }

    internal static string FormatSucceededText(BoardCardRunSummaryView run, string wf)
    {
        var parts = new List<string>(3) { $"✓ {wf}" };
        if (run.TotalSteps is > 0)
        {
            var done = Math.Clamp(run.CompletedSteps ?? run.TotalSteps.Value, 0, run.TotalSteps.Value);
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{done}/{run.TotalSteps.Value}"));
        }

        if (run.StartedAt is { } begun && run.EndedAt is { } end && begun != default && end > begun)
        {
            var dur = FormatRecordedSeconds((end - begun).TotalSeconds);
            if (dur.Length > 0)
            {
                parts.Add(dur);
            }
        }

        return string.Join(" · ", parts);
    }

    internal static string BuildTooltip(BoardCardRunSummaryView run, DateTimeOffset now, bool active, bool waiting, bool stale)
    {
        var wf = WorkflowName(run);
        var err = string.Equals(run.Status, "failed", StringComparison.OrdinalIgnoreCase) ? BoardStopReason.Failed(run.Error).Short
            : string.Equals(run.Status, "cancelled", StringComparison.OrdinalIgnoreCase) ? BoardStopReason.Redact(run.Error)
            : string.Empty;
        var status = stale ? "stale"
            : run.LockWait is { } wait && active ? $"{LockWaitLabel(wait)} {FormatElapsed(wait.Since, now)}".TrimEnd()
            : BoardText.Clean(run.Status);
        var parts = new List<string>(5)
        {
            err.Length > 0 ? $"{wf} ({status}): {err}" : $"{wf} · {status} ({BoardText.Clean(run.RunId)})",
        };
        AppendStepTooltip(parts, run);
        AppendProgressTooltip(parts, run);
        var activity = FormatActivityText(ActivityAge(run, now), active, waiting, stale);
        if (activity.Length > 0)
        {
            parts.Add(activity);
        }

        return string.Join(" · ", parts);
    }

    internal static string WorkflowName(BoardCardRunSummaryView run) =>
        BoardText.Clean(run.Workflow) is { Length: > 0 } clean ? clean : BoardText.Clean(run.RunId);

    internal static List<BoardRunStepViewModel> BuildSteps(BoardCardRunSummaryView? run, DateTimeOffset now, bool stale)
    {
        if (run?.Steps is not { Count: > 0 } served)
        {
            return [];
        }

        return [.. served.Select(step => BuildStep(step, now, stale))];
    }

    private static BoardRunStepViewModel BuildStep(BoardCardRunStepView step, DateTimeOffset now, bool stale)
    {
        var id = BoardText.Clean(step.Id);
        var label = BoardText.Clean(step.Title) is { Length: > 0 } cleanTitle ? cleanTitle : id;
        var status = BoardText.Clean(step.Status);
        var isSucceeded = string.Equals(status, "succeeded", StringComparison.OrdinalIgnoreCase);
        var isWaiting = string.Equals(status, "waiting", StringComparison.OrdinalIgnoreCase);
        var isFailed = string.Equals(status, "failed", StringComparison.OrdinalIgnoreCase);
        var isRunningRaw = string.Equals(status, "running", StringComparison.OrdinalIgnoreCase);
        var isStale = isRunningRaw && stale;
        var isRunning = isRunningRaw && !isStale;
        var isPending = !isSucceeded && !isWaiting && !isFailed && !isRunningRaw;
        var glyph = StepGlyph(isSucceeded, isFailed, isWaiting, isStale, isRunning);
        var duration = FormatStepDuration(step, isRunningRaw || isWaiting, now);
        var summary = BuildStepSummary(id, label, isStale ? "stale" : status, duration);
        return new BoardRunStepViewModel(id, label, status, glyph, duration, isSucceeded, isRunning, isWaiting, isStale, isFailed, isPending, summary, summary);
    }

    private static string StepGlyph(bool isSucceeded, bool isFailed, bool isWaiting, bool isStale, bool isRunning) =>
        isSucceeded ? "✓"
        : isFailed ? "✕"
        : isWaiting ? "⏳"
        : isStale ? "⚠"
        : isRunning ? "⚡"
        : "○";

    private static string BuildStepSummary(string id, string label, string statusWord, string duration)
    {
        var head = string.Equals(label, id, StringComparison.Ordinal) || id.Length == 0 ? label : $"{label} ({id})";
        return duration.Length > 0 ? $"{head} · {statusWord} · {duration}" : $"{head} · {statusWord}";
    }

    private static string FormatStepDuration(BoardCardRunStepView step, bool active, DateTimeOffset now)
    {
        if (step.Seconds is { } seconds)
        {
            return FormatRecordedSeconds(seconds);
        }

        if (step.StartedAt is not { } started || started == default)
        {
            return string.Empty;
        }

        if (step.EndedAt is { } ended && ended != default && ended >= started)
        {
            return FormatRecordedSeconds((ended - started).TotalSeconds);
        }

        return active ? FormatElapsed(started, now) : string.Empty;
    }

    private static void AppendStepTooltip(List<string> parts, BoardCardRunSummaryView run)
    {
        var step = ActiveStepLabel(run);
        if (step.Length == 0)
        {
            return;
        }

        var stepId = BoardText.Clean(run.CurrentStepId);
        parts.Add(stepId.Length > 0 && !string.Equals(stepId, step, StringComparison.Ordinal)
            ? $"Step: {step} ({stepId})"
            : $"Step: {step}");
    }

    private static void AppendProgressTooltip(List<string> parts, BoardCardRunSummaryView run)
    {
        if (run.TotalSteps is > 0 && run.Outcome?.Undone(run.Status) != true)   // why: the served count takes skipped steps as done
        {
            var done = Math.Clamp(run.CompletedSteps ?? 0, 0, run.TotalSteps.Value);
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"Progress: {done}/{run.TotalSteps.Value}"));
        }
    }

    private static string FormatRecordedSeconds(double seconds) =>
        seconds < 0 ? string.Empty
        : seconds < 1 ? "<1s"
        : FormatCompactDuration(TimeSpan.FromSeconds(seconds));

    private static string FormatCompactDuration(TimeSpan duration)
    {
        if (duration.TotalSeconds < 1)
        {
            return "<1s";
        }

        if (duration.TotalMinutes < 1)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{(int)duration.TotalSeconds}s");
        }

        if (duration.TotalHours < 1)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{(int)duration.TotalMinutes}m");
        }

        if (duration.TotalDays < 1)
        {
            return duration.Minutes > 0
                ? string.Create(CultureInfo.InvariantCulture, $"{(int)duration.TotalHours}h {duration.Minutes}m")
                : string.Create(CultureInfo.InvariantCulture, $"{(int)duration.TotalHours}h");
        }

        return duration.Hours > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{(int)duration.TotalDays}d {duration.Hours}h")
            : string.Create(CultureInfo.InvariantCulture, $"{(int)duration.TotalDays}d");
    }
}

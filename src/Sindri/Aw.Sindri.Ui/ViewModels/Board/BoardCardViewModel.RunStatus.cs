using System.Globalization;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Live/recent workflow run status chip, step progress strip, elapsed time, and heartbeat/hang state on a stored board card (<see cref="BoardCardViewModel"/>, continued).</summary>
internal sealed partial class BoardCardViewModel
{
    private static readonly string[] _runProgressProperties =
    [
        nameof(HasActiveRun), nameof(IsRunChipRunning), nameof(IsRunChipStale), nameof(IsRunChipWaiting),
        nameof(LatestRunId), nameof(CanOpenWorkflowRun), nameof(OpenWorkflowRunTip), nameof(OpenWorkflowRunName),
        nameof(RunChipLabel), nameof(LatestRunText), nameof(LatestRunTooltip),
        nameof(StopReasonText), nameof(StopNextStep), nameof(HasStopReason), nameof(StopDetail), nameof(HasStopDetail),
        nameof(HasRunSteps), nameof(RunProgressHeader),
        nameof(RunActivityText), nameof(HasRunActivity), nameof(IsRunActivityStale),
    ];

    private BoardCardRunSummaryView? _latestRun;
    private IReadOnlyList<string> _decisions = [];

    private DateTimeOffset RunClockNow => (_ports.Clock ?? TimeProvider.System).GetUtcNow();

    private bool IsActivityStale =>
        IsRunRunning && !IsRunWaiting
        && BoardRunFormatting.ActivityAge(_latestRun, RunClockNow) is { } age
        && age >= BoardRunFormatting.StaleThreshold(_latestRun);

    /// <summary>True when the card has a linked or bound workflow run summary.</summary>
    public bool HasLatestRun => _latestRun is not null;

    /// <summary>True when the card's latest workflow run is currently queued or running.</summary>
    private bool IsRunRunning => _latestRun is not null
        && (string.Equals(_latestRun.Status, "running", StringComparison.OrdinalIgnoreCase)
            || string.Equals(_latestRun.Status, "queued", StringComparison.OrdinalIgnoreCase));

    /// <summary>True when the card's latest workflow run is waiting on the owner.</summary>
    private bool IsRunWaiting => _latestRun is not null
        && (string.Equals(_latestRun.Status, "waiting", StringComparison.OrdinalIgnoreCase)
            || (IsRunRunning && _decisions.Count > 0));

    /// <summary>True when the card's latest workflow run failed.</summary>
    private bool IsRunFailed => _latestRun is not null
        && string.Equals(_latestRun.Status, "failed", StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the card's latest workflow run succeeded.</summary>
    private bool IsRunSucceeded => _latestRun is not null
        && string.Equals(_latestRun.Status, "succeeded", StringComparison.OrdinalIgnoreCase);

    /// <summary>True while the card's latest workflow run is still in flight (running, queued, or waiting).</summary>
    internal bool HasActiveRun => IsRunRunning || IsRunWaiting;

    /// <summary>True when the inline run chip draws in the active accent color (running and healthy).</summary>
    public bool IsRunChipRunning => IsRunRunning && !IsRunWaiting && !IsRunChipStale;

    /// <summary>True when the inline run chip draws in amber (Needs you).</summary>
    public bool IsRunChipWaiting => IsRunWaiting;

    /// <summary>True when the inline run chip warns in amber because the live session has gone quiet past the heartbeat threshold.</summary>
    public bool IsRunChipStale => IsActivityStale;

    /// <summary>True when the inline run chip draws in red (failed).</summary>
    public bool IsRunChipFailed => IsRunFailed;

    /// <summary>True when the inline run chip draws in green (succeeded).</summary>
    public bool IsRunChipSucceeded => IsRunSucceeded;

    /// <summary>The cleaned run id ('&lt;slug&gt;@&lt;revision&gt;:&lt;occurrence&gt;') of the latest workflow run, or empty.</summary>
    public string LatestRunId => _latestRun is { RunId: { Length: > 0 } id } ? BoardText.Clean(id) : string.Empty;

    /// <summary>True when the Card Detail Panel can jump to the full workflow run page ('workflow-run/&lt;runId&gt;').</summary>
    public bool CanOpenWorkflowRun => LatestRunId.Length > 0;

#pragma warning disable CA1822, MA0041 // fixed button words bound from XAML
    /// <summary>Label for the detail panel's one-click workflow run link.</summary>
    public string OpenWorkflowRunText => "Open run ↗";
#pragma warning restore CA1822, MA0041

    /// <summary>Tooltip showing the target workflow-run route.</summary>
    public string OpenWorkflowRunTip => CanOpenWorkflowRun ? $"Open workflow-run/{LatestRunId}" : string.Empty;

    /// <summary>Accessible name for the detail panel's workflow run link.</summary>
    public string OpenWorkflowRunName => CanOpenWorkflowRun ? $"Open workflow run {LatestRunId}" : "Open workflow run";

    /// <summary>Compact inline workflow run status text (e.g. "⚡ Running bugfix · 14m · active 8s ago" or "⚠ Running bugfix · 14m · quiet 4m").</summary>
    public string LatestRunText => IsRunFailed ? $"{RunChipLabel}: {StopReasonText}" : RunChipLabel;

    /// <summary>Compact label. The failure reason wraps separately so a long step cannot hide it.</summary>
    public string RunChipLabel => BuildLatestRunText();

    /// <summary>Full tooltip for the inline workflow run chip, including step progress, heartbeat age, and failure error when present.</summary>
    public string? LatestRunTooltip => _latestRun is { } run
        ? BoardRunFormatting.BuildTooltip(run, RunClockNow, HasActiveRun, IsRunWaiting, IsRunChipStale)
        : null;

    /// <summary>Why the latest run stopped and what to do, or null while it has not: only a failed or waiting run has a reason.</summary>
    private BoardStopReason? StopReason =>
        IsRunFailed ? BoardStopReason.Failed(_latestRun?.Error)
        : IsRunWaiting ? BoardStopReason.Waiting(WaitingQuestion)
        : null;

    /// <summary>The reason the card draws under the run chip, or empty.</summary>
    public string StopReasonText => StopReason?.Short ?? string.Empty;

    /// <summary>What the owner does next, or empty.</summary>
    public string StopNextStep => StopReason?.NextStep ?? string.Empty;

    /// <summary>True when the run stopped and the card says why.</summary>
    public bool HasStopReason => StopReason is not null;

    /// <summary>The detail panel's selectable text: the whole reason, the failed step and the run.</summary>
    public string StopDetail => BuildStopDetail();

    /// <summary>True when the panel draws <see cref="StopDetail"/>; a served question already has its own banner there.</summary>
    public bool HasStopDetail => (HasStopReason && !HasWaitingQuestion) || CancelledError.Length > 0;

    // why: a cancelled run is not a stop the card explains, but what it recorded stays readable in the panel
    private string CancelledError =>
        string.Equals(_latestRun?.Status, "cancelled", StringComparison.OrdinalIgnoreCase) ? BoardStopReason.Redact(_latestRun?.Error) : string.Empty;

    /// <summary>Ordered workflow steps (completed, active, pending) rendered in the Card Detail Panel progress strip.</summary>
    public IReadOnlyList<BoardRunStepViewModel> RunSteps { get; private set => Set(ref field, value); } = [];

    /// <summary>True when the Card Detail Panel has workflow steps to render in its progress strip.</summary>
    public bool HasRunSteps => RunSteps.Count > 0;

    /// <summary>Compact header for the detail panel step progress strip (e.g. "STEPS · 1/3").</summary>
    public string RunProgressHeader => BuildRunProgressHeader();

    /// <summary>Compact session heartbeat/activity cue shown on the detail panel progress strip (e.g. "active 8s ago" or "⚠ quiet 4m").</summary>
    public string RunActivityText =>
        BoardRunFormatting.FormatActivityText(BoardRunFormatting.ActivityAge(_latestRun, RunClockNow), HasActiveRun, IsRunWaiting, IsRunChipStale);

    /// <summary>True when the detail panel progress strip has a live activity/heartbeat label to show.</summary>
    public bool HasRunActivity => RunActivityText.Length > 0;

    /// <summary>True when the detail panel activity label draws in amber (quiet past threshold).</summary>
    public bool IsRunActivityStale => IsRunChipStale;

    /// <summary>Why Auto-move left the card where it is (issue 5567), cleaned; empty when there is nothing to say.</summary>
    public string AutoMoveNote { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when Auto-move left the card and says why.</summary>
    public bool HasAutoMoveNote => AutoMoveNote.Length > 0;

    /// <summary>Cleaned question text when the run's live skill session waits on the owner, or empty.</summary>
    public string WaitingQuestion => _latestRun is { WaitingQuestion: { Length: > 0 } question } ? BoardText.Clean(question) : string.Empty;

    /// <summary>True when the run's live skill session is waiting with a question to show in the side rail.</summary>
    public bool HasWaitingQuestion => IsRunWaiting && WaitingQuestion.Length > 0;

    /// <summary>Live workflow launch session ref ('&lt;agent&gt;/snd-&lt;launchId&gt;'), or empty when none runs.</summary>
    internal string LatestRunLaunchSession => _latestRun is { LaunchSession: { Length: > 0 } session } ? BoardText.Clean(session) : string.Empty;

    /// <summary>Short issue tag for display ('#5430' for 'GH-5430', otherwise the issue key as-is).</summary>
    public string DisplayIssueTag =>
        IssueKey.StartsWith("GH-", StringComparison.OrdinalIgnoreCase) && IssueKey.Length > 3
            ? "#" + IssueKey[3..]
            : IssueKey;

    /// <summary>Card title with any redundant leading issue number/key stripped when <see cref="HasIssue"/> is true.</summary>
    public string DisplayTitle => StripLeadingIssuePrefix(Title, IssueKey, DisplayIssueTag);

    /// <summary>Readable card heading: title plus issue number/key (never a raw session or launch id).</summary>
    public string DisplayHeading => HasIssue ? $"{DisplayTitle} {DisplayIssueTag}" : Title;

    /// <summary>Navigates straight to the full workflow run detail view ('workflow-run/&lt;runId&gt;').</summary>
    internal void OpenWorkflowRun()
    {
        if (LatestRunId is { Length: > 0 } runId)
        {
            _ports.OpenWorkflowRun?.Invoke(runId);
        }
    }

    /// <summary>Rebuilds the detail panel step pills and raises change notifications for time-dependent run progress properties.</summary>
    internal void RefreshRunProgress()
    {
        var next = BoardRunFormatting.BuildSteps(_latestRun, RunClockNow, IsRunChipStale);
        if (!next.SequenceEqual(RunSteps))
        {
            RunSteps = next;
        }

        foreach (var name in _runProgressProperties)
        {
            OnChanged(name);
        }
    }

    private static string StripLeadingIssuePrefix(string title, string issueKey, string tag)
    {
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(issueKey))
        {
            return title;
        }

        var (lead, body) = SplitLeadingBracketTag(title);
        var trimmed = TrimIssuePrefix(body, issueKey) ?? TrimIssuePrefix(body, tag);
        return trimmed is not null ? lead + trimmed : title;
    }

    private static (string Lead, string Body) SplitLeadingBracketTag(string title)
    {
        if (!title.StartsWith('['))
        {
            return (string.Empty, title);
        }

        var close = title.IndexOf(']', StringComparison.Ordinal);
        return close > 1 && close + 1 < title.Length
            ? (title[..(close + 1)] + " ", title[(close + 1)..].TrimStart())
            : (string.Empty, title);
    }

    private static string? TrimIssuePrefix(string body, string prefix)
    {
        if (prefix.Length == 0 || body.Length <= prefix.Length)
        {
            return null;
        }

        if (!body.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || char.IsLetterOrDigit(body[prefix.Length]))
        {
            return null;
        }

        var rest = body[prefix.Length..].TrimStart(' ', '\t', ':', '-', '\u2013', '\u2014', '\u00b7', '/');
        return rest.Length > 0 ? rest : null;
    }

    private string BuildLatestRunText()
    {
        if (_latestRun is not { } run)
        {
            return string.Empty;
        }

        var wf = BoardRunFormatting.WorkflowName(run);
        if (IsRunWaiting)
        {
            return BoardRunFormatting.FormatWaitingText(run, wf, RunClockNow);
        }

        if (IsRunRunning)
        {
            return BoardRunFormatting.FormatRunningText(run, wf, RunClockNow, IsRunChipStale);
        }

        if (IsRunFailed)
        {
            var step = BoardRunFormatting.ActiveStepLabel(run);
            var target = step.Length > 0 ? step : wf;
            return $"✕ Failed {target}";
        }

        if (IsRunSucceeded)
        {
            return BoardRunFormatting.FormatSucceededText(run, wf);
        }

        if (string.Equals(run.Status, "cancelled", StringComparison.OrdinalIgnoreCase))
        {
            var step = BoardRunFormatting.ActiveStepLabel(run);
            return step.Length > 0 ? $"○ Cancelled {wf} ({step})" : $"○ Cancelled {wf}";
        }

        return $"{wf} · {BoardText.Clean(run.Status)}";
    }

    private string BuildStopDetail()
    {
        if (!HasStopDetail || _latestRun is not { } run)
        {
            return string.Empty;
        }

        List<string> lines = StopReason is { } stop ? [stop.Reason, stop.NextStep] : ["Cancelled."];
        if (BoardRunFormatting.ActiveStepLabel(run) is { Length: > 0 } step)
        {
            lines.Add($"{(IsRunFailed ? "Failed step" : "Step")}: {step}");
        }

        lines.Add($"Run: {LatestRunId}");
        if (!IsRunWaiting && BoardStopReason.Redact(run.Error) is { Length: > 0 } error)
        {
            lines.Add($"Error: {error}");
        }

        return string.Join('\n', lines);
    }

    private string BuildRunProgressHeader()
    {
        if (_latestRun is { TotalSteps: > 0 } run)
        {
            var done = Math.Clamp(run.CompletedSteps ?? 0, 0, run.TotalSteps.Value);
            return string.Create(CultureInfo.InvariantCulture, $"STEPS · {done}/{run.TotalSteps.Value}");
        }

        if (RunSteps.Count > 0)
        {
            var done = RunSteps.Count(static s => s.IsSucceeded);
            return string.Create(CultureInfo.InvariantCulture, $"STEPS · {done}/{RunSteps.Count}");
        }

        return string.Empty;
    }
}

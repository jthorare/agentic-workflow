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
        nameof(StopReasonText), nameof(StopNextStep), nameof(HasStopReason), nameof(HasCardStopReason), nameof(StopDetail), nameof(HasStopDetail),
        nameof(CanRerun), nameof(CanContinue), nameof(RerunText), nameof(RerunName), nameof(RerunTip), nameof(ContinueName), nameof(RerunStatusText), nameof(IsRerunning), nameof(CanPressRerun),
        nameof(HasRunSteps), nameof(RunProgressHeader),
        nameof(RunActivityText), nameof(HasRunActivity), nameof(IsRunActivityStale),
        nameof(ShowsRunChip), nameof(OutcomeText), nameof(HasOutcomeText),
    ];

    private BoardCardRunSummaryView? _latestRun;
    private IReadOnlyList<string> _decisions = [];

    /// <summary>The card's first open decision, or null.</summary>
    internal string? DecisionId => _decisions.Count > 0 ? _decisions[0] : null;

    private DateTimeOffset RunClockNow => (_ports.Clock ?? TimeProvider.System).GetUtcNow();

    private bool IsActivityStale =>
        IsRunRunning && !IsRunWaiting && _latestRun?.LockWait is null   // a queued run's wait file is its sign of life
        && BoardRunFormatting.ActivityAge(_latestRun, RunClockNow) is { } age
        && age >= BoardRunFormatting.StaleThreshold(_latestRun);

    /// <summary>True when the card has a linked or bound workflow run summary.</summary>
    public bool HasLatestRun => _latestRun is not null;

    /// <summary>The card's long run chip: only for what the served line can't say, a quiet agent or a queued test lock.</summary>
    public bool ShowsRunChip => HasLatestRun && (!HasServedStatus || IsRunChipStale || _latestRun?.LockWait is not null || LineLeavesTheRunOut);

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
    public bool IsRunChipWaiting => IsRunWaiting && (!IsDoneColumn || IsSessionAsking);

    // why: an agent that stopped in its live session to ask is in no Needs You list, so even a done card keeps showing it
    private bool IsSessionAsking => IsRunWaiting && _latestRun?.LaunchSession is { Length: > 0 };

    /// <summary>True when the inline run chip warns in amber because the live session has gone quiet past the heartbeat threshold.</summary>
    public bool IsRunChipStale => IsActivityStale && !IsDoneColumn;

    /// <summary>True when the inline run chip draws in red (failed).</summary>
    public bool IsRunChipFailed => IsRunFailed && !IsDoneColumn;

    /// <summary>True when the inline run chip draws in green (succeeded).</summary>
    public bool IsRunChipSucceeded => IsRunSucceeded && !EndedUndone;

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
    public string LatestRunText => IsRunChipFailed ? $"{RunChipLabel}: {StopReasonText}" : RunChipLabel;

    /// <summary>Compact label. The failure reason wraps separately so a long step cannot hide it.</summary>
    public string RunChipLabel => BuildLatestRunText();

    /// <summary>Full tooltip for the inline workflow run chip, including step progress, heartbeat age, and failure error when present.</summary>
    public string? LatestRunTooltip => _latestRun is { } run
        ? BoardRunFormatting.BuildTooltip(run, RunClockNow, HasActiveRun, IsRunWaiting, IsRunChipStale)
        : null;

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
        if (IsDoneColumn)
        {
            next = next.ConvertAll(static step => step with { IsFailed = false });
        }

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
            return FailedRunText(run, wf);
        }

        if (IsRunSucceeded)
        {
            return UndoneOutcome is { } said ? Labels.BoardRunEnded(said.Kind, wf) : BoardRunFormatting.FormatSucceededText(run, wf);
        }

        if (string.Equals(run.Status, "cancelled", StringComparison.OrdinalIgnoreCase))
        {
            var step = BoardRunFormatting.ActiveStepLabel(run);
            return step.Length > 0 ? $"○ Cancelled {wf} ({step})" : $"○ Cancelled {wf}";
        }

        return $"{wf} · {BoardText.Clean(run.Status)}";
    }

    // a run from before the card was done is old news; one that Done itself started still failed
    private string FailedRunText(BoardCardRunSummaryView run, string wf)
    {
        var target = BoardRunFormatting.ActiveStepLabel(run) is { Length: > 0 } step ? step : wf;
        return IsDoneColumn && run.BeforeDone ? $"○ Stopped {target}" : $"✕ Failed {target}";
    }

    private string BuildRunProgressHeader()
    {
        if (_latestRun is { TotalSteps: > 0 } run && !EndedUndone)   // why: the served count takes skipped steps as done; the pills below do not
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

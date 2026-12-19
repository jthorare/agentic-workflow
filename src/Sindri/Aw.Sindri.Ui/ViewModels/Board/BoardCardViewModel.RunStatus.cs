using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Live/recent workflow run status chip state on a stored board card (<see cref="BoardCardViewModel"/>, continued).</summary>
internal sealed partial class BoardCardViewModel
{
    private BoardCardRunSummaryView? _latestRun;
    private IReadOnlyList<string> _decisions = [];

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

    /// <summary>True when the inline run chip draws in the active accent color.</summary>
    public bool IsRunChipRunning => IsRunRunning && !IsRunWaiting;

    /// <summary>True when the inline run chip draws in amber (Needs you).</summary>
    public bool IsRunChipWaiting => IsRunWaiting;

    /// <summary>True when the inline run chip draws in red (failed).</summary>
    public bool IsRunChipFailed => IsRunFailed;

    /// <summary>True when the inline run chip draws in green (succeeded).</summary>
    public bool IsRunChipSucceeded => IsRunSucceeded;

    /// <summary>Compact inline workflow run status text (e.g. "⚡ Running stage-todo-design…" or "✕ Failed stage-in-progress-build: ...").</summary>
    public string LatestRunText => BuildLatestRunText();

    /// <summary>Full tooltip for the inline workflow run chip, including the full failure error when present.</summary>
    public string? LatestRunTooltip => BuildLatestRunTooltip();

    /// <summary>Full cleaned failure error of the latest workflow run, or empty when none.</summary>
    public string LatestRunError => _latestRun is { Error: { Length: > 0 } err } ? BoardText.Clean(err) : string.Empty;

    /// <summary>True when the latest workflow run recorded an error message.</summary>
    public bool HasLatestRunError => LatestRunError.Length > 0;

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

    private string BuildLatestRunText()
    {
        if (_latestRun is not { } run)
        {
            return string.Empty;
        }

        var wf = BoardText.Clean(run.Workflow) is { Length: > 0 } clean ? clean : BoardText.Clean(run.RunId);
        if (IsRunWaiting)
        {
            return $"⏳ Needs you · {wf}";
        }

        if (IsRunRunning)
        {
            return $"⚡ Running {wf}…";
        }

        if (IsRunFailed)
        {
            var err = ShortRunError(run.Error);
            return err.Length > 0 ? $"✕ Failed {wf}: {err}" : $"✕ Failed {wf}";
        }

        if (IsRunSucceeded)
        {
            return $"✓ {wf}";
        }

        return string.Equals(run.Status, "cancelled", StringComparison.OrdinalIgnoreCase)
            ? $"○ Cancelled {wf}"
            : $"{wf} · {BoardText.Clean(run.Status)}";
    }

    private string? BuildLatestRunTooltip()
    {
        if (_latestRun is not { } run)
        {
            return null;
        }

        var wf = BoardText.Clean(run.Workflow) is { Length: > 0 } clean ? clean : BoardText.Clean(run.RunId);
        var err = BoardText.Clean(run.Error);
        return err.Length > 0
            ? $"{wf} ({BoardText.Clean(run.Status)}): {err}"
            : $"{wf} · {BoardText.Clean(run.Status)} ({BoardText.Clean(run.RunId)})";
    }

    private static string ShortRunError(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var firstLine = raw.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? string.Empty;
        var clean = BoardText.Clean(firstLine);
        return clean.Length > 80 ? clean[..79] + "…" : clean;
    }
}

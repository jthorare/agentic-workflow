using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>
/// The status the server made for the card (seam A): its word, its colour and its one line are drawn as served (<see cref="BoardCardViewModel"/>, continued). A card with no status
/// (a live-session card, or an older server) keeps what the screen reads from the card itself.
/// </summary>
internal sealed partial class BoardCardViewModel
{
    private CardStatusView? _status;
    private bool _radarStale;
    private string? _tickedLine;

    /// <summary>True when the server said the card's status; the card then draws its one line.</summary>
    public bool HasServedStatus => _status is not null;

    /// <summary>The word of the card: in the sidebar and on top of the panel.</summary>
    public string StatusWord => SaysEnded ? Labels.BoardSessionEnded : _status is not { } served ? DerivedWord : IsStarting ? Labels.BoardStarting : BoardText.Clean(served.Word);

    /// <summary>The one line, with how long it has been so while something runs or waits.</summary>
    public string CardLine
    {
        get
        {
            if (SaysEnded && _status is not null)
            {
                return Labels.BoardSessionEnded;
            }

            if (_status is not { } served)
            {
                return string.Empty;
            }

            if (IsStarting)
            {
                return Labels.BoardStartingAgent;
            }

            var line = BoardText.Clean(served.Line);
            if (Since is not { } since)
            {
                return line;
            }

            var age = RunClockNow - since;
            return age.TotalMinutes < 1 ? line : $"{line} · {Labels.ReviewsAge(age)}";
        }
    }

    /// <summary>What the live list and the panel's pill say.</summary>
    public string AgentStatusText => SaysBackgroundWork ? CardLine : StatusWord;

    // the server's one quiet "Running" is work left in the background, and the word alone would hide that
    internal bool SaysBackgroundWork => !IsStarting && _status is { } served && Says(served.Word, "Running") && Says(served.Tone, "quiet");

    /// <summary>True when the line counts minutes, so the clock changes it.</summary>
    public bool LineCounts => Since is not null;

    // when the line's count began: only the server says it, and only for something that runs or waits
    private DateTimeOffset? Since =>
        !IsStarting && _status is { } served && (Says(served.Tone, "active") || Says(served.Tone, "waiting") || Says(served.Word, "Waiting") || SaysBackgroundWork) ? served.Since : null;

    /// <summary>The line's colour is that of a card with nothing to do.</summary>
    public bool IsLineQuiet => ToneIs("quiet") is true;

    /// <summary>The sidebar row and the panel read the same colours as the line.</summary>
    public bool IsToneActive => IsStarting || (ToneIs("active") ?? IsActive);

    /// <summary>True when the PR has a failing check or a conflict and the card isn't done.</summary>
    public bool IsPrBroken => !IsDoneColumn && _pr is not null && (string.Equals(_pr.Ci, "fail", StringComparison.Ordinal) || _pr.Conflict == true);

    /// <summary>True when the owner has something to do here: it waits, it stopped, its PR is broken or it is left behind.</summary>
    public bool WantsYou => IsWaiting || IsFailed || IsPrBroken || IsLeftBehind;

    /// <summary>The red border: the served tone; without one, a broken PR or a failed latest run, never for a done card or while a run waits on the owner.</summary>
    public bool IsFailed => ToneIs("failed") ?? (!IsDoneColumn && !IsRunWaiting && (IsPrBroken || IsRunFailed));

    /// <summary>True for a card that is only a session, when that session asks.</summary>
    private bool IsSessionAloneAsking => IsSessionOnly && string.Equals(SessionState, "asking", StringComparison.OrdinalIgnoreCase);

    /// <summary>The amber border: the served tone; without one, a PR that waits on a review, an asking session or a run that waits on the owner.</summary>
    public bool IsWaiting => ToneIs("waiting") ?? (!IsFailed && (
        IsSessionAloneAsking
        || IsSessionAsking
        || (!IsDoneColumn && (IsRunWaiting
            || (_pr is not null && (string.Equals(_pr.Review, "waiting", StringComparison.Ordinal) || string.Equals(_pr.Review, "changes_requested", StringComparison.Ordinal)))))));

    /// <summary>The blue border: a Start in flight or the served tone; without one, a session or run at work with nothing in its way.</summary>
    public bool IsActive => IsStarting || (ToneIs("active") ?? (!IsFailed && !IsWaiting && (
        IsSessionOnly ? string.Equals(SessionState, "running", StringComparison.OrdinalIgnoreCase)
        : IsAtWork)));

    private string DerivedWord =>
        IsRunChipWaiting || IsRunChipRunning ? LatestRunText
        : IsFailed ? "Failed"
        : IsWaiting ? "Waiting · Open Rex"
        : IsActive ? "Running"
        : "Idle";

    // a Start in flight is newer than what the server said last
    private bool? ToneIs(string tone) => _status is { } served ? Says(IsStarting ? "active" : served.Tone, tone) : null;

    // the word is read out too when the line doesn't begin with it
    private string SpokenStatus
    {
        get
        {
            if (IsStarting)
            {
                return Labels.BoardStartingAgent;
            }

            if (_status is not { } served)
            {
                return string.Empty;
            }

            var (word, line) = (BoardText.Clean(served.Word), BoardText.Clean(served.Line));
            return line.StartsWith(word, StringComparison.OrdinalIgnoreCase) ? line : $"{word}, {line}";
        }
    }

    // a failed run under a calm line (not while a Start is in flight), and the run of a card that is off the radar
    private bool LineLeavesTheRunOut =>
        (!IsStarting && IsRunChipFailed && ToneIs("failed") is false) || (HasActiveRun && _status is { } served && Says(served.Word, "Hands-off"));

    /// <summary>Raises the line when the clock changed its text.</summary>
    internal void RefreshLine()
    {
        var line = CardLine;
        if (!string.Equals(line, _tickedLine, StringComparison.Ordinal))
        {
            _tickedLine = line;
            OnChanged(nameof(CardLine));
            if (SaysBackgroundWork)
            {
                OnChanged(nameof(DetailAgentStatus));
            }
        }
    }

    /// <summary>Takes the radar's bucket off the card while the radar is out of date, and puts it back after a good sync.</summary>
    /// <param name="stale">True while the last GitHub sync failed.</param>
    internal void SetRadarStale(bool stale)
    {
        if (_radarStale == stale)
        {
            return;
        }

        _radarStale = stale;
        Bucket = RadarBucket;
        RebuildVisualDerived();
    }

    private BoardBucket? RadarBucket => _radarStale ? null : BoardBucket.Of(_pr?.Radar);

    private static bool Says(string value, string word) => string.Equals(value, word, StringComparison.Ordinal);
}

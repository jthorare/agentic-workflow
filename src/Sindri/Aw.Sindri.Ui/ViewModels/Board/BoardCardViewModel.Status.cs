using System.Globalization;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>
/// The status the server made for the card (seam A): its word, its colour and its one line are drawn as served (<see cref="BoardCardViewModel"/>, continued). A card with no status
/// (a live-session card, or an older server) keeps what the screen reads from the card itself.
/// </summary>
internal sealed partial class BoardCardViewModel
{
    private CardStatusView? _status;

    /// <summary>True when the server said the card's status; the card then draws its one line.</summary>
    public bool HasServedStatus => _status is not null;

    /// <summary>The word of the card: in the sidebar and on top of the panel.</summary>
    public string StatusWord => _status is { } served ? BoardText.Clean(served.Word) : DerivedWord;

    /// <summary>The one line, with how long it has been so while something runs or waits.</summary>
    public string CardLine
    {
        get
        {
            if (_status is not { } served)
            {
                return string.Empty;
            }

            var line = BoardText.Clean(served.Line);
            var age = Says(served.Tone, "active") || Says(served.Tone, "waiting") || Says(served.Word, "Waiting")
                ? Age(RunClockNow - served.Since)
                : string.Empty;
            return age.Length == 0 ? line : $"{line} · {age}";
        }
    }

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

    /// <summary>The amber border: the served tone; without one, a PR that waits on a review, an asking session or a run that waits on the owner.</summary>
    public bool IsWaiting => ToneIs("waiting") ?? (!IsFailed && (
        (IsSessionOnly && string.Equals(SessionState, "asking", StringComparison.OrdinalIgnoreCase))
        || IsSessionAsking
        || (!IsDoneColumn && (IsRunWaiting
            || (_pr is not null && (string.Equals(_pr.Review, "waiting", StringComparison.Ordinal) || string.Equals(_pr.Review, "changes_requested", StringComparison.Ordinal)))))));

    /// <summary>The blue border: a Start in flight or the served tone; without one, a session or run at work with nothing in its way.</summary>
    public bool IsActive => IsStarting || (ToneIs("active") ?? (!IsFailed && !IsWaiting && (
        IsSessionOnly ? string.Equals(SessionState, "running", StringComparison.OrdinalIgnoreCase)
        : IsAtWork)));

    // whole minutes, hours or days: a line that counts seconds would draw the eye all the time
    private static string Age(TimeSpan age) =>
        age.TotalMinutes < 1 ? string.Empty
        : age.TotalHours < 1 ? string.Create(CultureInfo.InvariantCulture, $"{(int)age.TotalMinutes} min")
        : age.TotalDays < 1 ? string.Create(CultureInfo.InvariantCulture, $"{(int)age.TotalHours} h")
        : string.Create(CultureInfo.InvariantCulture, $"{(int)age.TotalDays} d");

    private string DerivedWord =>
        IsRunChipWaiting || IsRunChipRunning ? LatestRunText
        : IsFailed ? "Failed"
        : IsWaiting ? "Waiting · Open Rex"
        : IsActive ? "Running"
        : "Idle";

    private bool? ToneIs(string tone) => _status is { } served ? Says(served.Tone, tone) : null;

    private static bool Says(string value, string word) => string.Equals(value, word, StringComparison.Ordinal);
}

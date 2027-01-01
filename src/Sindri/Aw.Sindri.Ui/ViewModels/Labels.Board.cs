using System.Globalization;
using Aw.Kernel;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the Work page's board and its open-PR radar (boards spec PR 4, D14). Never a served sentence.</summary>
internal static partial class Labels
{
    /// <summary>The Board | List switcher's Board side.</summary>
    internal const string BoardLayout = "Board";

    /// <summary>The Board | List | Wall switcher's List side.</summary>
    internal const string ListLayout = "List";

    /// <summary>The Board | List | Wall switcher's Wall side (boards spec PR 12).</summary>
    internal const string WallLayout = "Wall";

    /// <summary>The switcher's accessible name.</summary>
    internal const string WorkLayoutSwitch = "Work layout";

    /// <summary>The board picker's accessible name.</summary>
    internal const string BoardPicker = "Choose a board";

    /// <summary>The board before its first answer.</summary>
    internal const string BoardReading = "Reading the board…";

    /// <summary>Work with no board at all.</summary>
    internal const string BoardNone = "No board yet. Cards and open PRs show here once Sindri has a board.";

    /// <summary>A column with no card.</summary>
    internal const string BoardColumnEmpty = "No cards";

    /// <summary>A column whose cards are all hidden by the live filter.</summary>
    internal const string BoardColumnNoMatch = "No cards match";

    /// <summary>The button that clears the live filter.</summary>
    public const string BoardFilterClear = "Clear";

    /// <summary>Accessible name of the button that clears the live filter.</summary>
    public const string BoardFilterClearName = "Clear the filter";

    /// <summary>A column whose name has nothing visible in it.</summary>
    internal const string BoardColumnUnnamed = "Unnamed column";

    /// <summary>The radar filter with nothing to show.</summary>
    internal const string BoardRadarEmpty = "No PRs left behind. Every open PR is moving.";

    /// <summary>The call to action when no GitHub source feeds the radar.</summary>
    internal const string BoardConnectGithub = "Connect GitHub for PR Radar";

    /// <summary>The tag on a card that is an open PR and nothing else.</summary>
    internal const string BoardPrOnly = "PR only";

    /// <summary>Why a live-session card can't be moved.</summary>
    internal const string BoardSessionPinnedTip = "This card comes from a live agent session. It can't be moved.";

    /// <summary>Badge on a running live-session card.</summary>
    internal const string BoardSessionRunning = "Running";

    /// <summary>Badge on an asking live-session card.</summary>
    internal const string BoardSessionWaiting = "Waiting";

    /// <summary>Badge on an idle live-session card.</summary>
    internal const string BoardSessionIdle = "Idle";

    /// <summary>The word of a card whose agent ended.</summary>
    internal const string BoardSessionEnded = "Ended";

    /// <summary>The tag on a card the owner took out of automation.</summary>
    internal const string BoardHandsOffTag = "Hands-off";

    /// <summary>The tag on a draft PR.</summary>
    internal const string BoardDraft = "Draft";

    /// <summary>The card action that opens the PR popover.</summary>
    internal const string BoardOpenPr = "Open PR";

    /// <summary>The popover's link button.</summary>
    internal const string BoardOpenOnGithub = "Open on GitHub";

    /// <summary>The menu entry that opens the card's GitHub issue.</summary>
    internal const string BoardOpenIssue = "Open issue";

    /// <summary>What a link to the card's issue opens: names GitHub only when the resolved link points to GitHub.</summary>
    /// <param name="tag">The issue tag (such as '#34' or 'ENG-123'), or empty.</param>
    /// <param name="link">The resolved issue page, or null when the issue has no page to open.</param>
    /// <returns>The accessible name, or empty when there is no issue tag.</returns>
    internal static string BoardOpenIssueName(string tag, Uri? link) =>
        string.IsNullOrWhiteSpace(tag)
            ? string.Empty
            : string.Equals(link?.Host, "github.com", StringComparison.OrdinalIgnoreCase)
                || string.Equals(link?.Host, "www.github.com", StringComparison.OrdinalIgnoreCase)
                ? $"Open issue {tag} on GitHub"
                : $"Open issue {tag}";

    /// <summary>The note of a linked PR that Sindri has no state for.</summary>
    internal const string BoardPrStateUnknown = "PR state unknown";

    /// <summary>The line when the system refused the link.</summary>
    internal const string BoardLinkRefused = "Couldn't open the link.";

    /// <summary>Why Open in Rex is off.</summary>
    internal const string BoardRexOff = "No Rex block is linked to this card.";

    /// <summary>The card action that starts the PR babysitter.</summary>
    internal const string BoardStartBabysitter = "Start babysitter";

    /// <summary>The card action that takes the card out of automation.</summary>
    internal const string BoardHandsOff = "Hands-off";

    /// <summary>Why an action is off when Sindri has no route for it yet.</summary>
    internal const string BoardNotYet = "Not available yet.";

    /// <summary>The radar bucket of a PR that only needs its merge.</summary>
    internal const string BoardBucketReady = "Ready to merge";

    /// <summary>The radar bucket of a PR whose review sat for an hour.</summary>
    internal const string BoardBucketReview = "Review waiting";

    /// <summary>The radar bucket of a PR with a failing check.</summary>
    internal const string BoardBucketCi = "CI failing";

    /// <summary>The radar bucket of a PR that can't merge.</summary>
    internal const string BoardBucketConflicts = "Conflicts";

    /// <summary>The radar bucket of a PR nobody touched.</summary>
    internal const string BoardBucketStale = "Stale > 24h";

    /// <summary>The Open in Rex action.</summary>
    internal static string BoardOpenInRex => Action("FocusRexSession");

    /// <summary>The line of a card while its Start is in flight.</summary>
    internal const string BoardStartingAgent = "Starting agent…";
    internal const string BoardTerminalNotConnected = "Not connected yet. Type when the agent's prompt shows.";

    /// <summary>The word of a card while its Start is in flight.</summary>
    internal const string BoardStarting = "Starting";

    /// <summary>The radar pill: "PRs left behind (3)".</summary>
    /// <param name="count">How many PRs are left behind.</param>
    /// <returns>The words.</returns>
    internal static string BoardLeftBehind(int count) => string.Create(CultureInfo.InvariantCulture, $"PRs left behind ({count})");

    /// <summary>The radar pill's accessible name: "PRs left behind (3), filter on".</summary>
    /// <param name="count">How many PRs are left behind.</param>
    /// <param name="on">Whether the filter is on.</param>
    /// <returns>The words.</returns>
    internal static string BoardLeftBehindName(int count, bool on) => BoardLeftBehind(count) + (on ? ", filter on" : ", filter off");

    /// <summary>The strip's card count: "7 cards".</summary>
    /// <param name="count">How many cards the board shows.</param>
    /// <returns>The words.</returns>
    internal static string BoardCards(int count) => Count(count, "card", "cards");

    /// <summary>The strip's PR-only count: "3 PR only".</summary>
    /// <param name="count">How many PR-only cards the board shows.</param>
    /// <returns>The words.</returns>
    internal static string BoardPrOnlyCount(int count) => string.Create(CultureInfo.InvariantCulture, $"{count} {BoardPrOnly}");

    /// <summary>A bucket with its count: "Ready to merge 2".</summary>
    /// <param name="label">The bucket.</param>
    /// <param name="count">How many PRs are in it.</param>
    /// <returns>The words.</returns>
    internal static string BoardBucketCount(string label, int count) => string.Create(CultureInfo.InvariantCulture, $"{label} {count}");

    /// <summary>A column's accessible name: "In Review, 3 cards".</summary>
    /// <param name="column">The column.</param>
    /// <param name="count">How many cards it shows.</param>
    /// <returns>The words.</returns>
    internal static string BoardColumnName(string column, int count) => column + ", " + BoardCards(count);

    /// <summary>A filtered column's count: "1 of 2".</summary>
    /// <param name="shown">How many cards match the filter.</param>
    /// <param name="total">How many cards the column holds.</param>
    /// <returns>The words.</returns>
    internal static string BoardColumnFilteredCount(int shown, int total) => string.Create(CultureInfo.InvariantCulture, $"{shown} of {total}");

    /// <summary>A filtered column's accessible name: "In Review, 1 of 2 cards".</summary>
    /// <param name="column">The column.</param>
    /// <param name="shown">How many cards match the filter.</param>
    /// <param name="total">How many cards the column holds.</param>
    /// <returns>The words.</returns>
    internal static string BoardColumnFilteredName(string column, int shown, int total) =>
        string.Create(CultureInfo.InvariantCulture, $"{column}, {shown} of {BoardCards(total)}");

    /// <summary>A card's sessions: "2 sessions".</summary>
    /// <param name="count">How many sessions are linked.</param>
    /// <returns>The words.</returns>
    internal static string BoardSessions(int count) => Count(count, "session", "sessions");

    /// <summary>A card's worktrees: "1 worktree".</summary>
    /// <param name="count">How many worktrees are tracked.</param>
    /// <returns>The words.</returns>
    internal static string BoardWorktrees(int count) => Count(count, "worktree", "worktrees");

    /// <summary>The strip's line when the GitHub source can't be trusted: "GitHub isn't syncing (SND-INDEX-401). The radar may be out of date."</summary>
    /// <param name="code">The source's last failure code, or null.</param>
    /// <returns>The words.</returns>
    internal static string BoardGithubStale(string? code) =>
        code is { Length: > 0 } ? $"GitHub isn't syncing ({code}). The radar may be out of date." : "GitHub hasn't synced yet. The radar may be out of date.";

    /// <summary>A read that failed: the reason follows. The cards stay.</summary>
    /// <param name="error">The failure.</param>
    /// <returns>The words.</returns>
    internal static string BoardFailed(Error error) => "Couldn't read the board just now. " + InstanceRefused(error);

    /// <summary>Open in Rex with no Sindri to ask.</summary>
    internal const string SindriNotRunningForRex = "Couldn't open it in Rex: Sindri is not running.";

    /// <summary>Open in Rex is waiting for Rex.</summary>
    internal const string RexOpening = "Opening Rex...";

    /// <summary>Open in Rex that failed: the reason follows.</summary>
    /// <param name="error">The failure.</param>
    /// <returns>The words.</returns>
    internal static string BoardRexFailed(Error error) => "Couldn't open it in Rex. " + InstanceRefused(error);

    /// <summary>A PR's review state in words; empty when there is none to say.</summary>
    /// <param name="review">none, waiting, changes_requested or approved, as served.</param>
    /// <returns>The words; a word this build doesn't know shows as itself.</returns>
    internal static string BoardReview(string? review) => review switch
    {
        null or "" or "none" => string.Empty,
        "waiting" => "Review requested",
        "changes_requested" => "Changes requested",
        "approved" => "Approved",
        _ => review,
    };

    /// <summary>A cancelled check in words: "Bash tests didn't run" (#6883).</summary>
    /// <param name="notRun">The check, cleaned by the caller; null or empty when the server didn't name it.</param>
    /// <returns>The words.</returns>
    internal static string CheckNotRun(string? notRun) => notRun is { Length: > 0 } ? $"{notRun} didn't run" : "A check didn't run";

    /// <summary>A PR's CI state in words.</summary>
    /// <param name="ci">none, pass, fail, running or cancelled, as served; null when unknown.</param>
    /// <param name="notRun">The cancelled check, cleaned by the caller.</param>
    /// <returns>The words; a word this build doesn't know shows as itself.</returns>
    internal static string BoardCi(string? ci, string? notRun = null) => ci switch
    {
        null or "" => "CI unknown",
        "none" => "No CI",
        "pass" => "CI passing",
        "fail" => "CI failing",
        "running" => "CI running",
        "cancelled" => CheckNotRun(notRun),
        _ => ci,
    };

    /// <summary>Display label for a live session's provider id.</summary>
    /// <param name="provider">Wire provider id ('claude-code', 'antigravity', 'codex', 'cursor').</param>
    /// <returns>Human-readable label.</returns>
    internal static string BoardProvider(string? provider) => provider?.Trim().ToUpperInvariant() switch
    {
        null or "" => string.Empty,
        "CLAUDE-CODE" or "CLAUDE" => "Claude Code",
        "ANTIGRAVITY" or "AGY" => "Antigravity",
        "CODEX" => "Codex",
        "CURSOR" => "Cursor",
        _ => provider.Trim(),
    };

    /// <summary>The chip of a run that succeeded and says the work was not done.</summary>
    internal static string BoardRunEnded(string kind, string workflow)
    {
        if (string.Equals(kind, "stopped", StringComparison.Ordinal))
        {
            return $"■ Stopped {workflow}";
        }

        return string.Equals(kind, "nothing", StringComparison.Ordinal) ? $"○ Nothing to do · {workflow}" : $"○ Ended {workflow}";
    }

    /// <summary>The run page's and the list's chip for a run that succeeded and says the work was not done.</summary>
    internal static (string Glyph, string Word) WfRunEnded(string kind)
    {
        if (string.Equals(kind, "stopped", StringComparison.Ordinal))
        {
            return ("■", "Stopped");
        }

        return ("○", string.Equals(kind, "nothing", StringComparison.Ordinal) ? "Nothing to do" : "Ended");
    }

    /// <summary>The runs table's Result cell of a run that did not do the work: the word, in front of any outputs.</summary>
    /// <param name="word">"Stopped", "Nothing to do" or "Ended".</param>
    /// <param name="result">The run's one-line outputs, or null.</param>
    /// <returns>The cell's text.</returns>
    internal static string WfRunEndedResult(string word, string? result) => string.IsNullOrEmpty(result) ? word : word + " \u00b7 " + result;
}

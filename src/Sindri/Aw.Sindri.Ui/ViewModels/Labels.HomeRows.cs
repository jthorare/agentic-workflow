using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the Home page as rows (home spec §7.1, §7.3).</summary>
internal static partial class Labels
{
    /// <summary>The heading of the rows that wait on the owner.</summary>
    internal const string HomeNeedsYouGroup = "Needs you";

    /// <summary>The heading of the rows that move without the owner.</summary>
    internal const string HomeMovingGroup = "Moving";

    /// <summary>The folded head of Moving: what moves, each kind that has a line (home spec §6.2).</summary>
    /// <param name="agents">Lines an agent moves.</param>
    /// <param name="runs">Lines CI moves.</param>
    /// <param name="others">Every other line.</param>
    /// <returns>The head's words.</returns>
    internal static string HomeMovingSummary(int agents, int runs, int others) =>
        $"{HomeMovingGroup}: {string.Join(", ", new[] { Counted(agents, "agent"), Counted(runs, "CI run"), Counted(others, "other") }.OfType<string>())}";

    /// <summary>The line after Moving's last shown one.</summary>
    /// <param name="total">All of Moving's lines.</param>
    /// <returns>The line.</returns>
    internal static string HomeShowAllInAgents(int total) => string.Create(CultureInfo.InvariantCulture, $"Show all {total} in Agents");

    private static string? Counted(int count, string word) =>
        count == 0 ? null : string.Create(CultureInfo.InvariantCulture, $"{count} {word}{(count == 1 ? string.Empty : "s")}");

    /// <summary>The tab of every kind.</summary>
    internal const string HomeTabAll = "All";

    /// <summary>The tab of reviews and PRs ready to merge.</summary>
    internal const string HomeTabReviews = "Reviews";

    /// <summary>The tab of mentions and messages.</summary>
    internal const string HomeTabMessages = "Messages";

    /// <summary>The tab of issues, todos, runs, decisions and questions.</summary>
    internal const string HomeTabWork = "Work";

    /// <summary>The tab of sessions and lanes.</summary>
    internal const string HomeTabAgents = "Agents";

    /// <summary>The tab of routine agent coordination, shown only while it holds a row.</summary>
    internal const string HomeTabMinion = "Minion";

    /// <summary>The heading of the minion queue's rows: they wait on agents, not on the owner.</summary>
    internal const string HomeMinionGroup = "Minion queue (routine, no action from you)";

    /// <summary>The one line the empty Messages tab shows while there is no Messages page (home spec §7.3).</summary>
    internal const string HomeMessagesLater = "Slack messages arrive in a later release.";

    /// <summary>Settings' switch that shows Home as rows.</summary>
    internal const string HomeAsRows = "Home as rows";

    /// <summary>The line under Settings' Home switch.</summary>
    internal const string HomeAsRowsNote = "One ranked list in place of the panels.";

    /// <summary>What a screen reader says for the tabs as a whole.</summary>
    internal const string HomeTabsName = "Home tabs";

    /// <summary>What a screen reader says for one tab: its word and its open count.</summary>
    /// <param name="tab">The tab's word.</param>
    /// <param name="count">Its open rows.</param>
    /// <returns>The name.</returns>
    internal static string HomeTabName(string tab, int count) => string.Create(CultureInfo.InvariantCulture, $"{tab}, {count}");

    /// <summary>The one plain line a tab with no rows shows (home spec §7.3).</summary>
    /// <param name="tab">The tab's word.</param>
    /// <returns>The line.</returns>
    internal static string HomeNothingIn(string tab) => $"Nothing in {tab}";

    /// <summary>The page's title.</summary>
    internal const string HomeTitle = "Home";

    /// <summary>The object cell of a row that leads with its id: the repo it is in.</summary>
    /// <param name="repo">The repo's name.</param>
    /// <returns>The cell's text.</returns>
    internal static string HomeObjectRepo(string repo) => $"repo {repo}";

    /// <summary>The sub-line of a limited row: when its limit resets.</summary>
    internal static string HomeResets(string day, string time) => $"Resets {day} at {time}";

    /// <summary>The sub-line of a limited row whose reset has passed; no day when it was today.</summary>
    internal static string HomeReset(string? day, string time) => $"Reset {(day is null ? string.Empty : day + " ")}at {time}. Not resumed yet.";

    /// <summary>The object cell of a session's row.</summary>
    /// <param name="session">The session's name.</param>
    /// <returns>The cell's text.</returns>
    internal static string HomeObjectSession(string session) => $"session {session}";

    /// <summary>The reason word the why cell shows for a row that blocks fewer than 2 (home spec §4.2 "Reason words"), or null for a kind with no fixed word.</summary>
    /// <param name="kind">The row's kind, such as 'pr-ready-merge'.</param>
    /// <returns>The word, or null.</returns>
    internal static string? HomeReason(string kind) => kind switch
    {
        "pr-ready-merge" => "ready",
        "review-requested" => "review requested",
        "review-new-commits" => "new commits",
        "mention" => "mention",
        "dm" => "DM",
        "thread-reply" => "reply",
        "keyword" => "keyword",
        "run-failed" => "failed",
        "issue-assigned" => "assigned",
        "todo-due" => "due",
        "system" => "setup",
        "agent-asking" => "asking",
        "agent-limited" => "limited",
        _ => null,
    };
}

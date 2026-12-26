using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the Projects page's rows, views, sort and groups (issue 3717, frames round 11). The health reason is served and never here.</summary>
internal static partial class Labels
{
    /// <summary>The Needs me view's tab.</summary>
    internal const string ProjectsViewNeedsMe = "Needs me";

    /// <summary>The My work view's tab.</summary>
    internal const string ProjectsViewMyWork = "My work";

    /// <summary>The Projects view's tab: every open project.</summary>
    internal const string ProjectsViewAll = "Projects";

    /// <summary>The Triage view's tab.</summary>
    internal const string ProjectsViewTriage = "Triage";

    /// <summary>A view's tab as a screen reader says it: "Needs me, 6 projects".</summary>
    internal static string ProjectsViewName(string view, int count) => string.Create(CultureInfo.InvariantCulture, $"{view}, {count} {(count == 1 ? "project" : "projects")}");

    /// <summary>The Sort button's label word.</summary>
    internal const string ProjectsSortLabel = "Sort";

    /// <summary>The Sort menu's heading.</summary>
    internal const string ProjectsSortBy = "Sort by";

    /// <summary>The Group button's label word.</summary>
    internal const string ProjectsGroupLabel = "Group";

    /// <summary>The Group menu's heading.</summary>
    internal const string ProjectsGroupBy = "Group by";

    /// <summary>The Last activity sort.</summary>
    internal const string ProjectsSortActivity = "Last activity";

    /// <summary>The Last activity sort's hint in the menu.</summary>
    internal const string ProjectsSortActivityHint = "newest first";

    /// <summary>The Target date sort.</summary>
    internal const string ProjectsSortTarget = "Target date";

    /// <summary>The Target date sort's hint.</summary>
    internal const string ProjectsSortTargetHint = "soonest first";

    /// <summary>The Name sort.</summary>
    internal const string ProjectsSortName = "Name";

    /// <summary>The Name sort's hint.</summary>
    internal const string ProjectsSortNameHint = "A to Z";

    /// <summary>Grouping by health.</summary>
    internal const string ProjectsGroupHealth = "Health";

    /// <summary>Grouping by health's hint in the menu.</summary>
    internal const string ProjectsGroupHealthHint = "off track, at risk…";

    /// <summary>Grouping by state.</summary>
    internal const string ProjectsGroupState = "State";

    /// <summary>Grouping by state's hint.</summary>
    internal const string ProjectsGroupStateHint = "in progress, planned…";

    /// <summary>Grouping by repo.</summary>
    internal const string ProjectsGroupRepo = "Repo";

    /// <summary>Grouping by repo's hint.</summary>
    internal const string ProjectsGroupRepoHint = "one group per repo";

    /// <summary>No grouping: the button and the menu say the same words.</summary>
    internal const string ProjectsGroupNone = "No grouping";

    /// <summary>The Sort or Group button's accessible name: "Sort: Last activity".</summary>
    internal static string ProjectsMenuButtonName(string label, string word) => label + ": " + word;

    /// <summary>A health group's head for Sindri's level; a level this build doesn't know is shown as served, first letter up.</summary>
    internal static string ProjectHealthGroup(string? level) => level switch
    {
        null or "" => ProjectsNoOpenPrs,
        "offTrack" => "Off track",
        "atRisk" => "At risk",
        "unknown" => "CI not checked",
        "onTrack" => "On track",
        _ => ServedWord(level),
    };

    /// <summary>The group of projects with no open PR that is not a draft (health null), by health or by repo.</summary>
    internal const string ProjectsNoOpenPrs = "No open PRs";

    /// <summary>The failed-read line's tail while the owner's grouping is Health or Repo: the rows show state groups instead.</summary>
    internal const string ProjectsGroupedByStateUntilThen = " · grouped by state until then";

    /// <summary>The first health group's hint, on the right of its head.</summary>
    internal const string ProjectsHealthHint = "derived from each project’s open PRs";

    /// <summary>The column heads, left to right.</summary>
    internal const string ProjectsColumnProject = "Project";

    /// <summary>The PRs column's head.</summary>
    internal const string ProjectsColumnPrs = "PRs";

    /// <summary>The Items column's head.</summary>
    internal const string ProjectsColumnItems = "Items";

    /// <summary>The Agents column's head.</summary>
    internal const string ProjectsColumnAgents = "Agents";

    /// <summary>Open the reason when a server omits the distinct count.</summary>
    internal const string ProjectPrBlockers = "Blockers";

    /// <summary>The blocked subset of the open PR total.</summary>
    internal static string ProjectBlockedPrs(int count) => string.Create(CultureInfo.InvariantCulture, $"{count} blocked");

    /// <summary>The Waiting on column's head.</summary>
    internal const string ProjectsColumnBlockedOn = "Waiting on";

    /// <summary>The Target column's head.</summary>
    internal const string ProjectsColumnTarget = "Target";

    /// <summary>The Active column's head.</summary>
    internal const string ProjectsColumnActive = "Active";

    /// <summary>The Waiting on cell when the server says a PR waits on the owner.</summary>
    internal const string ProjectBlockedOnYou = "you";

    /// <summary>The Waiting on cell in Needs me when a PR waits on the owner's review: the ask after "you".</summary>
    internal const string ProjectBlockedOnYouReview = "you · review";

    /// <summary>The search field's placeholder.</summary>
    internal const string ProjectsSearchPlaceholder = "Search name, note, lead";

    /// <summary>The search field's placeholder under <see cref="ProjectsBarLabelsFrom"/>: the long one would not fit; the window is at least 1000 wide (Size.WindowMinWidth), where the box is wide enough for it, so no shorter fallback exists.</summary>
    internal const string ProjectsSearchPlaceholderShort = "Search projects";

    /// <summary>The search field's accessible name.</summary>
    internal const string ProjectsSearchName = "Search projects";

    /// <summary>The search field's count: "2 of 32" (the rows of the view shown).</summary>
    internal static string ProjectsSearchCount(int shown, int of) => string.Create(CultureInfo.InvariantCulture, $"{shown} of {of}");

    /// <summary>A row that matched the search only in its note (the note itself is not printed on a row).</summary>
    internal const string ProjectMatchedInNote = "matched in note";

    /// <summary>The search with no match: its title.</summary>
    internal static string ProjectsSearchNone(string query) => "No project matches “" + query + "”";

    /// <summary>The search with no match: what search looks at.</summary>
    internal const string ProjectsSearchNoneBody = "Search looks at the name, the state, the Linear key, the note and the lead.";

    /// <summary>The key that clears the search, on its button.</summary>
    internal const string ProjectsClearSearchKey = "Esc";

    /// <summary>The search with no match: its button.</summary>
    internal const string ProjectsClearSearch = "Clear search";

    /// <summary>The footer's key hints while the search field has focus.</summary>
    internal static readonly (string Key, string Word)[] ProjectsSearchKeyHints =
    [
        ("Esc", "clear"),
        ("↓", "to the list"),
        ("Enter", "open"),
    ];

    /// <summary>A group head's toggle: "Off track, 3, collapsed".</summary>
    internal static string ProjectsGroupToggleName(string heading, int count, bool collapsed) =>
        string.Create(CultureInfo.InvariantCulture, $"{heading}, {count}, {(collapsed ? "collapsed" : "expanded")}");

    /// <summary>A target before today: "Nov 12 passed".</summary>
    internal static string ProjectTargetPassed(string day) => day + " passed";

    /// <summary>The Items cell: "5/12" (done of all, cancelled ones left out).</summary>
    internal static string ProjectItems(int done, int total) => string.Create(CultureInfo.InvariantCulture, $"{done}/{total}");

    /// <summary>A row's age: "&lt;1m", minutes, hours, days, then weeks.</summary>
    internal static string ProjectRowAge(TimeSpan age) => age.TotalDays switch
    {
        < 7 => RowAge(age),
        _ => string.Create(CultureInfo.InvariantCulture, $"{(int)(age.TotalDays / 7)}w"),
    };

    private static readonly Dictionary<string, string> _prStateWords = new(StringComparer.Ordinal)
    {
        ["ciRed"] = "CI red",
        ["waiting"] = "waiting on review",
        ["unknown"] = "CI not checked",
        ["ready"] = "ready",
        ["draft"] = "draft",
    };

    /// <summary>One PR glyph's words for a screen reader: "2 CI red".</summary>
    internal static string ProjectPrGlyphName(string state, int count) =>
        string.Create(CultureInfo.InvariantCulture, $"{count} ")
        + (string.Equals(state, "draft", StringComparison.Ordinal) && count != 1 ? "drafts" : _prStateWords.GetValueOrDefault(state, state));

    /// <summary>The heading of an open-PR state group in a project's sheet (#2971).</summary>
    internal static string ProjectPrStateHeading(string state)
    {
        var word = _prStateWords.GetValueOrDefault(state, state);
        return word.Length == 0 ? word : char.ToUpperInvariant(word[0]) + word[1..];
    }

    /// <summary>The page width from which the Agents column shows (issue 3717 qa: 868 and up keeps every column).</summary>
    internal const double ProjectsAgentsFrom = 868;

    /// <summary>The page width from which Items and the legacy health reason show (808 to 867 drops Agents only; under 808 the 1000-wide set: name, PRs, Waiting on, Target, Active).</summary>
    internal const double ProjectsWideFrom = 808;

    /// <summary>The page width from which the Sort and Group buttons keep their label words; narrower, only the values show and the search box gets the width (issue 4153).</summary>
    internal const double ProjectsBarLabelsFrom = 1100;

    /// <summary>The Needs me view with no project.</summary>
    internal const string ProjectsNeedsMeEmptyTitle = "Nothing waits on you";

    /// <summary>The Needs me view's empty body.</summary>
    internal const string ProjectsNeedsMeEmptyBody = "No PR waits on your review, and no project you lead has red CI.";

    /// <summary>The My work view with no project.</summary>
    internal const string ProjectsMyWorkEmptyTitle = "No projects of yours yet";

    /// <summary>The My work view's empty body (decisions comment: attached projects are not in My work).</summary>
    internal const string ProjectsMyWorkEmptyBody = "Projects you lead or make by hand show here, grouped by state.";

    /// <summary>The Triage view when Linear is connected and the queue has no active issues (#5249).</summary>
    internal const string ProjectsTriageClearTitle = "Triage queue is clear";

    /// <summary>The Triage view's clear-queue explanation.</summary>
    internal const string ProjectsTriageClearBody = "Incoming Linear triage issues show up here for review, snooze, or starting bug-to-pr.";

    /// <summary>The Triage view when Linear is not connected (#5249).</summary>
    internal const string ProjectsTriageDisconnectedTitle = "Connect Linear to triage issues";

    /// <summary>The Triage view's disconnected explanation.</summary>
    internal const string ProjectsTriageDisconnectedBody = "Connect your Linear workspace to review triage issues and auto-start bug-to-pr when you're on call.";

    /// <summary>The On-Call Auto-Triage banner heading.</summary>
    internal const string ProjectsTriageOnCallHeading = "On-Call Auto-Triage";

    /// <summary>On-Call Auto-Triage pill when enabled.</summary>
    internal const string ProjectsTriageOnCallOn = "On";

    /// <summary>On-Call Auto-Triage pill when disabled.</summary>
    internal const string ProjectsTriageOnCallOff = "Off";

    /// <summary>Button text to enable On-Call Auto-Triage.</summary>
    internal const string ProjectsTriageTurnOn = "Turn on";

    /// <summary>Button text to disable On-Call Auto-Triage.</summary>
    internal const string ProjectsTriageTurnOff = "Turn off";

    /// <summary>Triage row action button labels.</summary>
    internal const string ProjectsTriageSendToBoard = "→ Triage board";
    internal const string ProjectsTriageStartBugToPr = "Start bug-to-pr";
    internal const string ProjectsTriageAccept = "Accept";
    internal const string ProjectsTriageSnooze = "Snooze";
    internal const string ProjectsTriageDuplicate = "Duplicate";
    internal const string ProjectsTriageDecline = "Decline";

    /// <summary>The empty views' button to every project.</summary>
    internal const string ProjectsOpenAll = "Open Projects";

    /// <summary>The Triage view's button back to Needs me.</summary>
    internal const string ProjectsBackToNeedsMe = "Back to Needs me";

    /// <summary>The footer's key hints, key then word.</summary>
    /// <param name="paletteKey">The palette's key on this system, as the search field says it.</param>
    internal static (string Key, string Word)[] ProjectsKeyHints(string paletteKey) =>
    [
        ("j/k", "move"),
        ("Enter", "open"),
        ("/", "search"),
        ("o", "sort"),
        ("b", "group"),
        ("1-4", "view"),
        (paletteKey, "palette"),
    ];

    /// <summary>The footer's key hints in an empty view: no row keys.</summary>
    /// <param name="paletteKey">The palette's key on this system, as the search field says it.</param>
    internal static (string Key, string Word)[] ProjectsEmptyKeyHints(string paletteKey) =>
    [
        ("/", "search"),
        ("1-4", "view"),
        (paletteKey, "palette"),
    ];
}

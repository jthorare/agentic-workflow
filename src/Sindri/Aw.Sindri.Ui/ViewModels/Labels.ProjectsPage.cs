using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the Projects page's view models (projects page spec §3, §3.1). Never a served sentence.</summary>
internal static partial class Labels
{
    /// <summary>The page's name.</summary>
    internal const string ProjectsPageTitle = "Projects";

    /// <summary>The page before its first answer.</summary>
    internal const string ReadingProjects = "Reading projects…";

    /// <summary>The finished fold's title.</summary>
    internal const string ProjectsFinishedTitle = "Finished";

    /// <summary>The finished fold's reason line.</summary>
    internal const string ProjectsFinishedWhy = "Done or canceled in the last 14 days";

    /// <summary>The hidden fold's title.</summary>
    internal const string ProjectsHiddenTitle = "Hidden";

    /// <summary>The "+ Add project" button's words.</summary>
    internal const string ProjectsAddButton = "+ Add project";

    /// <summary>The label under a card's PR count.</summary>
    internal const string ProjectPrsLabel = "open PRs";

    /// <summary>A fold's words: "Finished (3)".</summary>
    internal static string ProjectFoldHeading(string title, int count) => string.Create(CultureInfo.InvariantCulture, $"{title} ({count})");

    /// <summary>A card of a project the store no longer holds.</summary>
    internal const string ProjectGone = "no longer synced from Linear";

    /// <summary>The quiet line under the Projects title when Linear is not set up.</summary>
    internal const string LinearNotConnected = "Linear not connected";

    /// <summary>The announcement when a project's sheet was open and the project was removed from somewhere else.</summary>
    internal const string ProjectRemovedElsewhere = "Removed elsewhere";

    /// <summary>The longest note the card's face shows, in characters.</summary>
    internal const int ProjectNoteFaceMax = 80;

    /// <summary>The Retry button on a failed read or failing freshness line.</summary>
    internal const string ProjectsRetry = "Retry";

    /// <summary>The button beside a failing GitHub freshness row.</summary>
    internal const string ProjectsConnectGitHub = "Connect GitHub";

    /// <summary>The button beside multiple failing sources that need reconnect.</summary>
    internal const string ProjectsOpenConnections = "Open Connections";

    /// <summary>One failing source's code entry in the freshness tooltip: "Linear: SND-CONTEXT-002".</summary>
    internal static string ProjectFreshnessDetailPart(string source, string code) =>
        (string.Equals(source, "linear-projects", StringComparison.Ordinal) || string.Equals(source, "linear", StringComparison.Ordinal) ? "Linear"
        : string.Equals(source, "github", StringComparison.Ordinal) ? "GitHub"
        : string.Equals(source, "context", StringComparison.Ordinal) ? "Context"
        : source) + ": " + code;

    /// <summary>The page when a read failed: the reason follows (never the code).</summary>
    internal static string ProjectsFailed(Error error) =>
        "Couldn't read the projects just now. " + (SindriApiReads.IsNotAnswering(error) ? "Sindri isn't answering. Try again in a moment." : Capitalised(UntrustedText.Block(error.Message)));

    /// <summary>One source's part of the freshness line: its name, then its served text. Context's text already names it ("Context is not answering").
    /// Sindri's row is served only when its own PR, check and agent read failed, and its text is that error's first line, so the app says what is missing instead.</summary>
    internal static string ProjectFreshnessPart(string source, string text) => source switch
    {
        "linear-projects" => "Linear projects " + text,
        "linear" => "Linear " + text,
        "github" => "GitHub " + text,
        "context" => text,
        "sindri" => ProjectSindriFactsMissing,
        _ => source + " " + text,
    };

    /// <summary>The freshness line's part when Sindri couldn't read its own PR, check and agent facts for the cards.</summary>
    internal const string ProjectSindriFactsMissing = "PRs, checks and agents couldn't be read just now";

    /// <summary>The freshness line's last part.</summary>
    internal static string ProjectViewer(string viewer) => "Linear says you're " + viewer;

    /// <summary>The freshness line's last part while Sindri has no working Linear key: the name is what Linear said earlier, not a live answer.</summary>
    internal static string ProjectViewerLastSeen(string viewer) => "last seen as " + viewer;

    /// <summary>What is wrong when Sindri has no Linear key, in plain words; the button beside it connects Linear.</summary>
    /// <param name="lastRead">When Linear was last read, as "14m ago"; empty when it never was.</param>
    /// <returns>The sentence.</returns>
    internal static string ProjectsNoKey(string lastRead) => "Sindri has no Linear key, so projects aren't refreshing." + (lastRead.Length > 0 ? " Last read " + lastRead + "." : string.Empty);

    /// <summary>A project state's word; a state this build doesn't know is shown as served, first letter up.</summary>
    internal static string ProjectStateWord(string? state) => state switch
    {
        null or "" => "No state",
        "inProgress" => "In progress",
        "planned" => "Planned",
        "paused" => "Paused",
        "backlog" => "Backlog",
        "done" => "Done",
        "canceled" or "cancelled" => "Canceled",
        _ => ServedWord(state),
    };

    // A word this build doesn't know, drawn plain with its first letter up; nothing left of it reads as no word.
    private static string ServedWord(string served) =>
        UntrustedText.Line(served) is { Length: > 0 } word ? char.ToUpperInvariant(word[0]) + word[1..] : string.Empty;

    /// <summary>A health's word; null for one this build doesn't know.</summary>
    internal static string? ProjectHealthWord(string? health) => health switch
    {
        "onTrack" => "on track",
        "atRisk" => "at risk",
        "offTrack" => "off track",
        _ => null,
    };

    /// <summary>The origin chip; null for a project the owner leads in Linear.</summary>
    internal static string? ProjectOriginChip(string origin) => origin switch
    {
        "attached" => "attached",
        "handMade" => "by hand",
        _ => null,
    };

    /// <summary>"MMM d" in the invariant culture.</summary>
    internal static string ProjectDate(DateTimeOffset date) => date.UtcDateTime.ToString("MMM d", CultureInfo.InvariantCulture);

    /// <summary>"Done Oct 23" or "Canceled Oct 18".</summary>
    internal static string ProjectFinishedOn(string? state, DateTimeOffset at) => ProjectStateWord(state) + " " + ProjectDate(at);

    /// <summary>"Lead: you" or "Lead: Sam Lee".</summary>
    internal static string ProjectLead(bool you, string? name) => "Lead: " + (you ? "you" : name ?? "unknown");

    /// <summary>"Target Jan 31"; a date that isn't yyyy-MM-dd is shown as served.</summary>
    internal static string ProjectTarget(string target) =>
        "Target " + (DateOnly.TryParseExact(target, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day.ToString("MMM d", CultureInfo.InvariantCulture) : UntrustedText.Line(target));

    /// <summary>"2h ago", or "just now".</summary>
    internal static string ProjectActive(TimeSpan age) => AgoWords(age);

    /// <summary>"12 open issues".</summary>
    internal static string ProjectOpenIssues(int count) => string.Create(CultureInfo.InvariantCulture, $"{count} open {(count == 1 ? "issue" : "issues")}");

    /// <summary>"2 open PRs".</summary>
    internal static string ProjectOpenPrs(int count) => string.Create(CultureInfo.InvariantCulture, $"{count} open {(count == 1 ? "PR" : "PRs")}");

    /// <summary>"repos: web-app, api": each repo by its name, without the GitHub owner.</summary>
    internal static string ProjectRepos(IEnumerable<string> repos) => "repos: " + string.Join(", ", repos.Select(r => r[(r.LastIndexOf('/') + 1)..]));

    internal const string ProjectStateOwnedByLinear = "Linear owns this project's state.";
    internal const string ProjectStateHidden = "Unhide this project first to change its state.";
    internal static string ProjectStatePickerHeading(string name) => "State for " + name;
    internal static string ProjectHideQuestion(string name) => $"Hide {name}?";
    internal static string ProjectUnhideQuestion(string name) => $"Unhide {name}?";
    internal static string ProjectOpenedLink(string name) => "Opened link for " + name;
}

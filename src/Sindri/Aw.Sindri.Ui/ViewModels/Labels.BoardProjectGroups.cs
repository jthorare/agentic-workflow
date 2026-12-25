using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>Copy for collapsible Linear project groups on the board (<see cref="Labels"/>, continued; issue 5253).</summary>
internal static partial class Labels
{
    internal const string BoardGroupByProject = "By project";
    internal const string BoardProjectUngrouped = "Ungrouped";
    internal const string BoardProjectOpenLink = "Open project in Linear";
    internal const string BoardProjectStaleDefault = "Linear project data may be out of date.";
    internal static string BoardGroupByProjectName(bool on) => on ? "Group by project, on" : "Group by project, off";
    internal static string BoardProjectGroupName(string name, int count, bool collapsed) => $"{name}, {BoardCards(count)}, {(collapsed ? "collapsed" : "expanded")}";
    internal static string BoardProjectBlocked(int count) => Count(count, "blocked decision", "blocked decisions");
    internal static string BoardProjectProofGaps(int count) => Count(count, "proof gap", "proof gaps");
    internal static string BoardProjectMergedPrs(int count) => Count(count, "merged PR", "merged PRs");
    internal static string BoardProjectOpen(int count) => string.Create(CultureInfo.InvariantCulture, $"{count} open");
    internal static string BoardProjectDone(int count) => string.Create(CultureInfo.InvariantCulture, $"{count} done");
    internal static string BoardProjectOpenReqs(int count) => string.Create(CultureInfo.InvariantCulture, $"{count} open in Linear");
}

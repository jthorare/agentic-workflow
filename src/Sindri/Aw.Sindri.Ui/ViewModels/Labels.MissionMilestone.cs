using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>Copy for the Linear milestone display on a mission (issue 6110).</summary>
internal static partial class Labels
{
    public const string MilestoneHeading = "Linear milestone";
    public const string MilestoneLoading = "Reading Linear milestone…";
    public const string MilestoneEmpty = "Not tied to a Linear milestone.";
    public const string MilestoneOpenLinear = "Open in Linear";
    public const string MilestoneUnlinked = "Not in Linear";
    public const string MilestoneDrifted = "Out of step";
    public const string MilestoneRetry = "Try again";
    internal static string MilestoneLinkedCount(int linked, int total) => string.Create(CultureInfo.InvariantCulture, $"{linked} of {total} stages in Linear");
    internal static string MilestoneIssuesCount(int count, bool hasMore) => hasMore
        ? string.Create(CultureInfo.InvariantCulture, $"Showing {count} {(count == 1 ? "issue" : "issues")}; Linear has more")
        : string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? "issue" : "issues")} in Linear");
    internal static string MilestoneMeta(string project, string? targetDate) => string.IsNullOrWhiteSpace(targetDate) ? project : $"{project} · Target {targetDate}";
    internal static string MilestoneFailed(Kernel.Error error) => "Couldn't read Linear milestone. " + InstanceRefused(error);
}

namespace Aw.Sindri.Ui.ViewModels.Missions;

/// <summary>One stage or Linear issue row in <see cref="MissionMilestoneViewModel"/> (issue 6110).</summary>
internal sealed record MissionMilestoneStageItem(string Stage, string Title, string? IssueKey = null, string? IssueState = null, bool IsDrifted = false)
{
    public bool HasIssue => !string.IsNullOrEmpty(IssueKey);
    public string StatusWord => HasIssue ? IssueState ?? string.Empty : Labels.MilestoneUnlinked;
    public string AccessibleName => HasIssue ? $"{Stage} {Title}, {IssueKey} {StatusWord}{(IsDrifted ? ", " + Labels.MilestoneDrifted : string.Empty)}" : $"{Stage} {Title}, {Labels.MilestoneUnlinked}";
}

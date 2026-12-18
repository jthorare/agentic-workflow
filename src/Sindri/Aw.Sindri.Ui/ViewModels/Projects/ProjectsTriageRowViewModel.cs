using System.Globalization;
using Aw.Sindri.Ui.Api.Linear;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>One interactive Linear triage row shown in Projects &gt; Triage (#5249).</summary>
internal sealed class ProjectsTriageRowViewModel : ObservableObject
{
    internal ProjectsTriageRowViewModel(LinearIssueRow row, DateTimeOffset now)
    {
        Key = row.Key;
        Title = row.Title;
        TeamKey = row.Team.Key;
        PriorityText = PriorityOf(row.Priority);
        IsUrgent = row.Priority == 1;
        IsBug = row.Labels.Any(static l => string.Equals(l.Name, "Bug", StringComparison.OrdinalIgnoreCase));
        LabelsText = string.Join(" · ", row.Labels.Select(static l => l.Name));
        HasLabels = LabelsText.Length > 0;
        AssigneeText = row.Assignee?.Name ?? "Unassigned";
        AgeText = AgeOf(row.UpdatedAt, now);
        MetaText = string.Join(" · ", new[] { TeamKey, AssigneeText, AgeText }.Where(static s => s.Length > 0));
    }

    /// <summary>Linear issue key (for example 'SPL-301').</summary>
    public string Key { get; }

    /// <summary>Linear issue title.</summary>
    public string Title { get; }

    /// <summary>Linear team key.</summary>
    public string TeamKey { get; }

    /// <summary>Priority pill text ('Urgent', 'High', 'Medium', 'Low', or empty).</summary>
    public string PriorityText { get; }

    /// <summary>True when priority is shown.</summary>
    public bool HasPriority => PriorityText.Length > 0;

    /// <summary>True when priority is Urgent (1).</summary>
    public bool IsUrgent { get; }

    /// <summary>True when the issue carries a Bug label.</summary>
    public bool IsBug { get; }

    /// <summary>Joined label names.</summary>
    public string LabelsText { get; }

    /// <summary>True when the issue has one or more labels.</summary>
    public bool HasLabels { get; }

    /// <summary>Assignee name or 'Unassigned'.</summary>
    public string AssigneeText { get; }

    /// <summary>Relative age since last update.</summary>
    public string AgeText { get; }

    /// <summary>Compact metadata line ('SPL · Joi · 2h').</summary>
    public string MetaText { get; }

    /// <summary>True while an action request is in flight for this row.</summary>
    public bool IsBusy { get; internal set => Set(ref field, value); }

    /// <summary>True while action buttons can be clicked.</summary>
    public bool CanAct => !IsBusy;

    /// <summary>Accessible name for the row itself.</summary>
    public string RowName => $"{Key} {Title}";

#pragma warning disable CA1822, MA0041 // fixed button labels bound by the view
    /// <summary>Accessible names for the five triage actions.</summary>
    public string StartText => Labels.ProjectsTriageStartBugToPr;

    public string AcceptText => Labels.ProjectsTriageAccept;

    public string SnoozeText => Labels.ProjectsTriageSnooze;

    public string DuplicateText => Labels.ProjectsTriageDuplicate;

    public string DeclineText => Labels.ProjectsTriageDecline;
#pragma warning restore CA1822, MA0041

    public string StartName => $"{Labels.ProjectsTriageStartBugToPr} for {Key}";

    public string AcceptName => $"{Labels.ProjectsTriageAccept} {Key}";

    public string SnoozeName => $"{Labels.ProjectsTriageSnooze} {Key}";

    public string DuplicateName => $"Mark {Key} as duplicate";

    public string DeclineName => $"{Labels.ProjectsTriageDecline} {Key}";

    internal void SetBusy(bool busy)
    {
        IsBusy = busy;
        OnChanged(nameof(CanAct));
    }

    internal bool Matches(string query) =>
        Key.Contains(query, StringComparison.OrdinalIgnoreCase)
        || Title.Contains(query, StringComparison.OrdinalIgnoreCase)
        || TeamKey.Contains(query, StringComparison.OrdinalIgnoreCase)
        || LabelsText.Contains(query, StringComparison.OrdinalIgnoreCase)
        || AssigneeText.Contains(query, StringComparison.OrdinalIgnoreCase);

    private static string PriorityOf(int priority) => priority switch
    {
        1 => "Urgent",
        2 => "High",
        3 => "Medium",
        4 => "Low",
        _ => string.Empty,
    };

    private static string AgeOf(DateTimeOffset updatedAt, DateTimeOffset now)
    {
        var elapsed = now - updatedAt;
        if (elapsed < TimeSpan.FromMinutes(1))
        {
            return "<1m";
        }

        if (elapsed < TimeSpan.FromHours(1))
        {
            return string.Create(CultureInfo.InvariantCulture, $"{(int)elapsed.TotalMinutes}m");
        }

        return elapsed < TimeSpan.FromDays(1)
            ? string.Create(CultureInfo.InvariantCulture, $"{(int)elapsed.TotalHours}h")
            : string.Create(CultureInfo.InvariantCulture, $"{(int)elapsed.TotalDays}d");
    }
}

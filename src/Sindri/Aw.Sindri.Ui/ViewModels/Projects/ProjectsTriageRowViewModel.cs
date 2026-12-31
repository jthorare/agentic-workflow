using Aw.Sindri.Contracts.Linear;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>One interactive Linear triage row shown in Projects &gt; Triage (#5249).</summary>
internal sealed class ProjectsTriageRowViewModel : ObservableObject
{
    private readonly LinearIssueRow _served;

    internal ProjectsTriageRowViewModel(LinearIssueRow row, DateTimeOffset now)
    {
        _served = row;
        Key = row.Key;
        Title = UntrustedText.Line(row.Title);
        TeamKey = row.Team.Key;
        PriorityText = row.Priority is >= 1 and <= 4 ? Labels.LinearPriority(row.Priority) : string.Empty;
        IsUrgent = row.Priority == 1;
        LabelsText = string.Join(" · ", row.Labels.Select(static l => UntrustedText.Line(l.Name)));
        HasLabels = LabelsText.Length > 0;
        AssigneeText = row.Assignee is { } who ? UntrustedText.Line(who.Name) : Labels.LinearUnassigned;
        AgeText = Labels.RowAge(now - row.UpdatedAt);
        MetaText = string.Join(" · ", new[] { TeamKey, AssigneeText, AgeText }.Where(static s => s.Length > 0));
    }

    /// <summary>Linear issue key (for example 'SPL-301').</summary>
    public string Key { get; }

    /// <summary>Linear issue title, drawn plain: it is Linear's text.</summary>
    public string Title { get; }

    /// <summary>Linear team key.</summary>
    public string TeamKey { get; }

    /// <summary>Priority pill text ('Urgent', 'High', 'Medium', 'Low', or empty).</summary>
    public string PriorityText { get; }

    /// <summary>True when priority is shown.</summary>
    public bool HasPriority => PriorityText.Length > 0;

    /// <summary>True when priority is Urgent (1).</summary>
    public bool IsUrgent { get; }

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
    /// <summary>Button labels for the triage actions.</summary>
    public string SendToBoardText => Labels.ProjectsTriageSendToBoard;

    public string StartText => Labels.ProjectsTriageStartBugToPr;

    public string AcceptText => Labels.ProjectsTriageAccept;

    public string SnoozeText => Labels.ProjectsTriageSnooze;

    public string DuplicateText => Labels.ProjectsTriageDuplicate;

    public string DeclineText => Labels.ProjectsTriageDecline;
#pragma warning restore CA1822, MA0041

    public string SendToBoardName => $"Send {Key} to Triage board";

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
        || _served.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
        || TeamKey.Contains(query, StringComparison.OrdinalIgnoreCase)
        || _served.Labels.Any(l => l.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
        || (_served.Assignee?.Name ?? AssigneeText).Contains(query, StringComparison.OrdinalIgnoreCase);
}

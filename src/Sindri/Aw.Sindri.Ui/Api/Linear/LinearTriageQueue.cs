namespace Aw.Sindri.Ui.Api.Linear;

/// <summary>Response of GET /sindri/linear/triage (#5249).</summary>
internal sealed record LinearTriageQueue(
    bool Connected,
    LinearPerson? Viewer,
    bool WriteEnabled,
    LinearFeed Feed,
    LinearTriageOnCall OnCall,
    IReadOnlyList<LinearIssueRow> Items,
    int SnoozedCount);

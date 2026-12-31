namespace Aw.Sindri.Contracts.Linear;

/// <summary>Response of GET /sindri/linear/triage (#5249).</summary>
public sealed record LinearTriageQueue(
    bool Connected,
    LinearPerson? Viewer,
    bool WriteEnabled,
    LinearFeed Feed,
    LinearTriageOnCall OnCall,
    IReadOnlyList<LinearIssueRow> Items,
    int SnoozedCount);

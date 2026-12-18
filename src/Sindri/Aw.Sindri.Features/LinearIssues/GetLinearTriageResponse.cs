namespace Aw.Sindri.Features.LinearIssues;

/// <summary>GET /sindri/linear/triage (#5249): active Linear triage items, connection state, and on-call auto-triage status.</summary>
/// <param name="Connected">True when a Linear source is configured and synced in Context.</param>
/// <param name="Viewer">The Linear workspace viewer, or null when unknown.</param>
/// <param name="WriteEnabled">True when a Linear write key is configured for write-through mutations.</param>
/// <param name="Feed">The Linear sync feed status.</param>
/// <param name="OnCall">On-call auto-triage status and summary.</param>
/// <param name="Items">Active Linear issues currently in the triage queue (snoozed/acted items filtered out until snooze expires).</param>
/// <param name="SnoozedCount">How many triage issues are currently snoozed locally.</param>
internal sealed record GetLinearTriageResponse(
    bool Connected,
    LinearPersonView? Viewer,
    bool WriteEnabled,
    LinearFeedView Feed,
    LinearTriageOnCallView OnCall,
    IReadOnlyList<LinearIssueRowView> Items,
    int SnoozedCount);

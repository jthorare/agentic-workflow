using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>One workflow in the list.</summary>
/// <param name="Slug">The name commands use.</param>
/// <param name="Name">The name for people.</param>
/// <param name="ActiveRevision">The revision triggers run, or null when the workflow is off.</param>
/// <param name="LatestRevision">The newest revision.</param>
/// <param name="ChangedBy">Who saved the newest revision: 'owner' or 'session:&lt;id&gt;'.</param>
/// <param name="ChangedAt">When the newest revision was saved.</param>
public sealed record WorkflowSummary(WorkflowSlug Slug, string Name, int? ActiveRevision, int LatestRevision, string ChangedBy, DateTimeOffset ChangedAt)
{
    public bool? Archived { get; init; }
    public string Trigger { get; init; } = "";
    public bool Paused { get; init; }
    public DateTimeOffset? NextRunAt { get; init; }
    public WorkflowLastRun? LastRun { get; init; }
    public IReadOnlyList<WorkflowRecentRun> Recent { get; init; } = [];
}

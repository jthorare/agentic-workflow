namespace Aw.Sindri.Contracts.Workshop;

/// <summary>One start of a repo's app in one worktree.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Repo">The repo's name.</param>
/// <param name="Worktree">The checkout.</param>
/// <param name="State">"starting", "ready", "stopping", "still-running", "stopped", "stopped-by-a-crash" or "failed".</param>
/// <param name="Detail">Why it ended or isn't ready, or null.</param>
/// <param name="Url">The page that opens, while the run is ready.</param>
/// <param name="StartedAt">When it started.</param>
/// <param name="EndedAt">When everything had ended, or null.</param>
/// <param name="Steps">Its steps, in order.</param>
public sealed record WorkshopRunView(
    string Id,
    string Repo,
    string Worktree,
    string State,
    string? Detail,
    string? Url,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    IReadOnlyList<WorkshopRunStepView> Steps)
{
    /// <summary>The loopback front-door proxy URL when active, or null.</summary>
    public string? FrontDoorUrl { get; init; }

    /// <summary>The loopback OTLP endpoint URL when active, or null.</summary>
    public string? OtelEndpoint { get; init; }
}

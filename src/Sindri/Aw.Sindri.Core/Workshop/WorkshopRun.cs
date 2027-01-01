using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Workshop;

/// <summary>One start of a repo's app in one worktree.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Repo">The repo's name.</param>
/// <param name="Worktree">The checkout it runs in.</param>
/// <param name="State">Where it is.</param>
/// <param name="Detail">Why it ended, isn't ready or is still running, or null.</param>
/// <param name="Url">The page that opens, once the run is ready; null before and after.</param>
/// <param name="StartedAt">When it started.</param>
/// <param name="EndedAt">When everything it started had ended, or null.</param>
/// <param name="Steps">Its steps, in order.</param>
public sealed record WorkshopRun(WorkshopRunId Id, string Repo, string Worktree, WorkshopRunState State, string? Detail, string? Url, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, IReadOnlyList<WorkshopRunStep> Steps)
{
    /// <summary>The loopback reverse-proxy front-door URL when the proxy is active, or null. Never contains the proxy auth token.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FrontDoorUrl { get; init; }

    /// <summary>The loopback OTLP/HTTP endpoint URL when span capture is active, or null. Never contains the bearer token.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OtelEndpoint { get; init; }
}

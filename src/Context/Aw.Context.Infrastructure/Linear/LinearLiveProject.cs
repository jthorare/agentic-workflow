namespace Aw.Context.Infrastructure.Linear;

/// <summary>A project as the LiveProject query and the project mutations serve it.</summary>
/// <param name="Id">The Id Linear serves.</param>
/// <param name="Name">The Name Linear serves.</param>
/// <param name="UpdatedAt">The UpdatedAt Linear serves.</param>
/// <param name="Description">The Description Linear serves.</param>
/// <param name="Url">The Url Linear serves.</param>
/// <param name="StartDate">The StartDate Linear serves ('yyyy-MM-dd').</param>
/// <param name="TargetDate">The TargetDate Linear serves ('yyyy-MM-dd').</param>
/// <param name="Status">The Status Linear serves.</param>
/// <param name="Lead">The Lead Linear serves.</param>
/// <param name="Teams">The Teams Linear serves, by key.</param>
internal sealed record LinearLiveProject(string Id, string Name, DateTimeOffset UpdatedAt, string? Description = null, string? Url = null, string? StartDate = null, string? TargetDate = null, LinearProjectStatus? Status = null, LinearNamed? Lead = null, LinearConnection<LinearTeamKey>? Teams = null);

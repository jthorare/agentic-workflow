using Aw.Context.Core.Sources;

namespace Aw.Context.Core.Linear;

/// <summary>A new project. Every reference is an id the caller already resolved; Context checks none of them against a team or an owner, Linear does.</summary>
/// <param name="Name">The name, 1 to 255 characters.</param>
/// <param name="TeamIds">The Linear ids of the project's teams; at least one.</param>
/// <param name="Description">The short summary, or null.</param>
/// <param name="LeadId">The lead's Linear user id, or null for none.</param>
/// <param name="StartDate">The planned start, or null.</param>
/// <param name="TargetDate">The planned end, or null.</param>
public sealed record LinearProjectDraft(
    string Name,
    IReadOnlyList<ExternalId> TeamIds,
    string? Description = null,
    ExternalId? LeadId = null,
    DateOnly? StartDate = null,
    DateOnly? TargetDate = null);

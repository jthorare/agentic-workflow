using Aw.Context.Core.Sources;

namespace Aw.Context.Core.Linear;

/// <summary>One project as Linear has it now: what a project write answers with and what the live read before a write sees (boards spec D5).</summary>
/// <param name="Id">The project's Linear id.</param>
/// <param name="Name">The name.</param>
/// <param name="Description">The short summary, or null when it has none.</param>
/// <param name="Url">The project's page in Linear, or null when Linear sent none.</param>
/// <param name="State">The status type ('backlog', 'planned', 'started', 'paused', 'completed' or 'canceled'), or null when Linear sent none.</param>
/// <param name="LeadId">The lead's Linear user id, or null for none.</param>
/// <param name="StartDate">The planned start, or null.</param>
/// <param name="TargetDate">The planned end, or null.</param>
/// <param name="TeamKeys">The keys of the project's teams, sorted.</param>
/// <param name="UpdatedAt">When Linear last changed it.</param>
public sealed record LinearProjectView(
    ExternalId Id,
    string Name,
    string? Description,
    string? Url,
    string? State,
    ExternalId? LeadId,
    DateOnly? StartDate,
    DateOnly? TargetDate,
    IReadOnlyList<string> TeamKeys,
    DateTimeOffset UpdatedAt);

using Aw.Context.Core.Sources;

namespace Aw.Context.Core.Linear;

/// <summary>One project of a team, as Linear lists it now (issue 6102). Name and lead came from Linear: untrusted.</summary>
/// <param name="Id">The project's Linear id.</param>
/// <param name="Name">The name.</param>
/// <param name="State">The status type ('backlog', 'planned', 'started', 'paused', 'completed' or 'canceled'), or null when Linear sent none.</param>
/// <param name="Url">The project's page in Linear, or null when Linear sent none.</param>
/// <param name="LeadName">The lead's name, or null for none.</param>
public sealed record LinearTeamProject(ExternalId Id, string Name, string? State, string? Url, string? LeadName);

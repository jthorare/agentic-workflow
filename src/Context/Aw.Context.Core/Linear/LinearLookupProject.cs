using Aw.Context.Core.Sources;

namespace Aw.Context.Core.Linear;

/// <summary>A project, for the project filter: who leads it and which teams share it.</summary>
/// <param name="Id">Linear's id.</param>
/// <param name="Name">Its name.</param>
/// <param name="State">The type of its status: backlog, planned, started, paused, completed or canceled; empty when Linear sends none.</param>
/// <param name="LeadId">The lead's Linear user id, or null.</param>
/// <param name="TeamIds">The Linear ids of every team it belongs to, teams the profile doesn't read included.</param>
public sealed record LinearLookupProject(ExternalId Id, string Name, string State, ExternalId? LeadId, IReadOnlyList<ExternalId> TeamIds);

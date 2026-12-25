using Aw.Context.Core.Sources;

namespace Aw.Context.Core.Linear;

/// <summary>An initiative, for the initiative filter. Its projects may belong to several teams.</summary>
/// <param name="Id">Linear's id.</param>
/// <param name="Name">Its name.</param>
/// <param name="Status">Its status as Linear spells it: Proposed, Planned, Active, Completed or Canceled.</param>
/// <param name="OwnerId">The owner's Linear user id, or null.</param>
/// <param name="ParentId">The parent initiative's Linear id, or null for a top one.</param>
/// <param name="ProjectIds">The Linear ids of its own projects; a child initiative's projects are listed on the child only.</param>
public sealed record LinearLookupInitiative(ExternalId Id, string Name, string Status, ExternalId? OwnerId, ExternalId? ParentId, IReadOnlyList<ExternalId> ProjectIds);

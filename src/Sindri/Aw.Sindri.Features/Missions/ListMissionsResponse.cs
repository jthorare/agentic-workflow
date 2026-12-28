using Aw.Sindri.Core.Missions;

namespace Aw.Sindri.Features.Missions;

/// <summary>Every mission, the newest first.</summary>
/// <param name="Missions">The missions.</param>
internal sealed record ListMissionsResponse(IReadOnlyList<MissionRow> Missions);

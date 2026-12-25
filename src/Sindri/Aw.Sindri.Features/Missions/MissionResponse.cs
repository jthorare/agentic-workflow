using Aw.Sindri.Core.Missions;

namespace Aw.Sindri.Features.Missions;

/// <summary>A mission and its stages: the answer of the read and of every write on one mission.</summary>
/// <param name="Mission">The mission.</param>
/// <param name="Stages">Its stages, by wave and then by id.</param>
internal sealed record MissionResponse(MissionRow Mission, IReadOnlyList<MissionStageRow> Stages);

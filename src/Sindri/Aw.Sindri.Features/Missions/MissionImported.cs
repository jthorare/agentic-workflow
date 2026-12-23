using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Missions;

/// <summary>The imported mission.</summary>
/// <param name="MissionId">The new mission's id.</param>
/// <param name="Waves">The wave of each stage.</param>
/// <param name="Cards">One card per stage.</param>
internal sealed record MissionImported(MissionId MissionId, IReadOnlyDictionary<StageId, int> Waves, IReadOnlyList<Core.Missions.Card> Cards);

using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Missions;

/// <summary>Imports a packet's three plan files as a mission.</summary>
/// <param name="Repo">The repo the mission changes.</param>
/// <param name="PlanFiles">Packet-relative path to text: <c>plan/tasks.json</c>, <c>plan/mission.json</c>, <c>plan/decisions.json</c> and the stage cards.</param>
/// <param name="RepoFiles">The repo's files at the base commit, for the write-scope rules.</param>
/// <param name="SharedFiles">The profile's <c>missions.sharedFiles</c> globs for this repo.</param>
internal sealed record ImportMissionRequest(
    string Repo, IReadOnlyDictionary<string, string> PlanFiles, IReadOnlyList<string> RepoFiles, IReadOnlyList<string> SharedFiles)
    : ICommand<MissionImported>;

/// <summary>The imported mission.</summary>
/// <param name="MissionId">The new mission's id.</param>
/// <param name="Waves">The wave of each stage.</param>
/// <param name="Cards">One card per stage.</param>
internal sealed record MissionImported(MissionId MissionId, IReadOnlyDictionary<StageId, int> Waves, IReadOnlyList<Core.Missions.Card> Cards);

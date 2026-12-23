using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Missions;

/// <summary>Imports a packet's three plan files as a mission.</summary>
/// <param name="Repo">The repo the mission changes.</param>
/// <param name="PlanFiles">Packet-relative path to text: plan/tasks.json, plan/mission.json, plan/decisions.json and the stage cards.</param>
/// <param name="RepoFiles">The repo's files at the base commit, for the write-scope rules.</param>
/// <param name="SharedFiles">The profile's missions.sharedFiles globs for this repo.</param>
internal sealed record ImportMissionRequest(
    string Repo, IReadOnlyDictionary<string, string> PlanFiles, IReadOnlyList<string> RepoFiles, IReadOnlyList<string> SharedFiles)
    : ICommand<MissionImported>;

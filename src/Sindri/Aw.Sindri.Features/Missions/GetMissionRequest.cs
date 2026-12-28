using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Missions;

/// <summary>One mission with its stages (GET /sindri/missions/{id}).</summary>
/// <param name="Mission">The mission's id.</param>
internal sealed record GetMissionRequest(string Mission) : IQuery<MissionResponse>;

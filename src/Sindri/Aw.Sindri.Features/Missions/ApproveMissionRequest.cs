using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Missions;

/// <summary>Approves the plan in force, which makes the mission's board. The owner's only.</summary>
/// <param name="Mission">The mission's id.</param>
/// <param name="Version">The version the caller saw.</param>
internal sealed record ApproveMissionRequest(string Mission, long Version) : ICommand<MissionResponse>;

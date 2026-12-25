using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Missions;

/// <summary>Ends the mission; agents and pull requests stay. The owner's only.</summary>
/// <param name="Mission">The mission's id.</param>
/// <param name="Version">The version the caller saw.</param>
internal sealed record CancelMissionRequest(string Mission, long Version) : ICommand<MissionResponse>;

using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Missions;

/// <summary>Stops new starts and merges. What runs keeps running.</summary>
/// <param name="Mission">The mission's id.</param>
/// <param name="Version">The version the caller saw.</param>
internal sealed record PauseMissionRequest(string Mission, long Version) : ICommand<MissionResponse>;

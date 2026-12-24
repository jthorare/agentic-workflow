using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Missions;

/// <summary>Lets a paused or replanned mission go on. The owner's only.</summary>
/// <param name="Mission">The mission's id.</param>
/// <param name="Version">The version the caller saw.</param>
internal sealed record ResumeMissionRequest(string Mission, long Version) : ICommand<MissionResponse>;

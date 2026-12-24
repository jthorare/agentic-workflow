using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Missions;

/// <summary>Lets a paused mission go on, after a pause or a red main. It does not accept a new revision: Approve does. The owner's only.</summary>
/// <param name="Mission">The mission's id.</param>
/// <param name="Version">The version the caller saw.</param>
internal sealed record ResumeMissionRequest(string Mission, long Version) : ICommand<MissionResponse>;

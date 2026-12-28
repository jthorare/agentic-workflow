using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Missions;

/// <summary>Approves the revision that waits: the first plan of a mission that is to-approve, which makes its board, or the proposed revision of one that is replanning. The owner's only.</summary>
/// <param name="Mission">The mission's id.</param>
/// <param name="Version">The version the caller saw.</param>
internal sealed record ApproveMissionRequest(string Mission, long Version) : ICommand<MissionResponse>;

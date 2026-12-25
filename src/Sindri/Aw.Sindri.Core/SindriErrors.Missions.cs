using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-MISSION-013: approving, resuming and cancelling a mission are the owner's; every agent session, the Mate included, is refused (missions spec).</summary>
    public static readonly ErrorDefinition MissionOwnersOnly = new("SND-MISSION-013", ErrorKind.Forbidden, "Approving, resuming and cancelling are yours. Do it in the app.");

    /// <summary>SND-MISSION-020: the mission route is a contract and not built yet; nothing was read or changed.</summary>
    public static readonly ErrorDefinition MissionsNotBuilt = new("SND-MISSION-020", ErrorKind.Unavailable, "Missions are not built yet");

    private static ErrorDefinition[] EveryMissions() => [MissionOwnersOnly, MissionsNotBuilt];
}

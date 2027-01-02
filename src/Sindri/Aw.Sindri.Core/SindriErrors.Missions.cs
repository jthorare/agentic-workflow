using Aw.Kernel;

namespace Aw.Sindri.Core;

/// <summary>The refusals of a mission import that have a code of their own.</summary>
public static partial class SindriErrors
{
    /// <summary>SND-MISSION-016: no objective proof criterion says what the mission must change.</summary>
    public static readonly ErrorDefinition MissionProofCriteriaMissing =
        new("SND-MISSION-016", ErrorKind.Invalid, "The mission has no objective proof criterion");

    /// <summary>SND-MISSION-017: a part of the post-ship audit has no objective criterion.</summary>
    public static readonly ErrorDefinition MissionAuditMissing =
        new("SND-MISSION-017", ErrorKind.Invalid, "The mission does not close with a whole post-ship audit");

    private static ErrorDefinition[] EveryMissions() => [MissionProofCriteriaMissing, MissionAuditMissing];
}

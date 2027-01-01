using Aw.Kernel;

namespace Aw.Sindri.Core;

/// <summary>The refusals of a mission import that have a code of their own.</summary>
public static partial class SindriErrors
{
    /// <summary>SND-MISSION-016: no objective proof criterion says what the mission must change.</summary>
    public static readonly ErrorDefinition MissionProofCriteriaMissing = new("SND-MISSION-016", ErrorKind.Invalid, "The mission has no objective proof criterion");

    private static ErrorDefinition[] EveryMissions() => [MissionProofCriteriaMissing];
}

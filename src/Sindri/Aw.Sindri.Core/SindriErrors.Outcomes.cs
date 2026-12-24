using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-OBS-004: an outcome result carries a contract version this build does not read (issue 5262).</summary>
    public static readonly ErrorDefinition OutcomeContractUnsupported = new("SND-OBS-004", ErrorKind.Invalid, "An outcome result has a contract version this build does not read");

    /// <summary>SND-OBS-005: an outcome metric definition or its bounds can't be counted (issue 5262).</summary>
    public static readonly ErrorDefinition OutcomeDefinitionInvalid = new("SND-OBS-005", ErrorKind.Invalid, "An outcome metric definition or its bounds can't be counted");

    private static ErrorDefinition[] EveryOutcomes() => [OutcomeContractUnsupported, OutcomeDefinitionInvalid];
}

using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-INST-409: the standing instructions changed since the caller read them (expectedSha256 mismatch).</summary>
    public static readonly ErrorDefinition InstructionsConflict = new(
        "SND-INST-409",
        ErrorKind.Conflict,
        "The standing instructions changed since you read them");

    private static ErrorDefinition[] EveryInstructions() => [InstructionsConflict];
}

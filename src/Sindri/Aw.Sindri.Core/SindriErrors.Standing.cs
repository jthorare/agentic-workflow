using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-STANDING-001: a standing instruction was written from an older text than the stored one; nothing was written (issue 6089).</summary>
    public static readonly ErrorDefinition StandingTextStale = new("SND-STANDING-001", ErrorKind.Conflict, "The standing instruction changed since it was read");

    private static ErrorDefinition[] EveryStanding() => [StandingTextStale];
}

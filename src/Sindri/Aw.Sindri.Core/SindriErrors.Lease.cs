using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-LEASE-004: the grant ran out while the ledger was busy; nothing is written until this process holds a new epoch (issue 7057).</summary>
    public static readonly ErrorDefinition LeasePaused = new("SND-LEASE-004", ErrorKind.Unavailable, "Sindri saves nothing right now, because this computer is very busy");

    private static ErrorDefinition[] EveryLease() => [LeasePaused];
}

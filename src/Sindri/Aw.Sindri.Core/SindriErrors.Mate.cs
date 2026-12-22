using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-MATE-001: the Mate is not running, so there is no session to attach to (Boards PR 8; fix: sindri mate restart).</summary>
    public static readonly ErrorDefinition MateNotRunning = new("SND-MATE-001", ErrorKind.NotFound, "The Centralized Mate is not running");

    /// <summary>SND-MATE-002: the Mate session could not be started (Boards PR 8).</summary>
    public static readonly ErrorDefinition MateStartFailed = new("SND-MATE-002", ErrorKind.Unavailable, "The Centralized Mate could not be started");

    /// <summary>SND-MATE-003: the Mate forwarder is not listening, so the Mate would have no route to Sindri (Boards PR 8).</summary>
    public static readonly ErrorDefinition MateForwarderDown = new("SND-MATE-003", ErrorKind.Unavailable, "The Mate forwarder is not listening");

    /// <summary>SND-MATE-004: the scratch store of a ledger scan for the Mate watch could not be written, so no event is offered and no progress is saved (issue 5730).</summary>
    public static readonly ErrorDefinition MateScanFailed = new("SND-MATE-004", ErrorKind.Unavailable, "The Mate watch could not scan the ledger");

    private static ErrorDefinition[] EveryMate() => [MateNotRunning, MateStartFailed, MateForwarderDown, MateScanFailed];
}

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

    /// <summary>SND-MATE-005: a watch is already running, and a home has one (issue 5730).</summary>
    public static readonly ErrorDefinition MateWatchBusy = new("SND-MATE-005", ErrorKind.Conflict, "A Mate watch is already running");

    /// <summary>SND-MATE-006: the watch's 'after' is neither an older cursor nor the offered one, so passing it would skip events (issue 5730).</summary>
    public static readonly ErrorDefinition MateCursorRefused = new("SND-MATE-006", ErrorKind.Invalid, "The Mate watch cursor was refused");

    /// <summary>SND-MATE-007: the watch's saved progress can't be read, saved or matched to the ledger; it is never reset (issue 5730).</summary>
    public static readonly ErrorDefinition MateProgressInvalid = new("SND-MATE-007", ErrorKind.Unavailable, "The Mate watch progress can't be used");

    /// <summary>SND-MATE-008: Rex or tmux did not say in time whether the Mate runs, so a start that may not replace one does nothing.</summary>
    public static readonly ErrorDefinition MateStandingUnknown = new("SND-MATE-008", ErrorKind.Unavailable, "Sindri can't tell whether the Mate is running");

    private static ErrorDefinition[] EveryMate() => [MateNotRunning, MateStartFailed, MateForwarderDown, MateScanFailed, MateWatchBusy, MateCursorRefused, MateProgressInvalid, MateStandingUnknown];
}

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

    /// <summary>SND-MATE-009: no chat with the Mate can be shown or written to: it isn't running, Sindri hasn't seen its session yet, its agent has none, or it has not reported its start yet (issue 5668).</summary>
    public static readonly ErrorDefinition MateChatUnavailable = new("SND-MATE-009", ErrorKind.Unavailable, "The Mate has no chat right now");

    /// <summary>SND-MATE-010: the message was written for another conversation than the one the Mate has now, so nothing was typed (issue 5668).</summary>
    public static readonly ErrorDefinition MateConversationChanged = new("SND-MATE-010", ErrorKind.Conflict, "The Mate has a new conversation");

    /// <summary>SND-MATE-011: the Mate shows a list to pick from, so nothing was typed (issue 5668; fix: answer in its terminal).</summary>
    public static readonly ErrorDefinition MateAsking = new("SND-MATE-011", ErrorKind.Conflict, "The Mate is asking a question");

    /// <summary>SND-MATE-012: the message id was used for another text, or is too old to tell whether it was typed, so nothing was typed (issue 5668; fix: send with a new id).</summary>
    public static readonly ErrorDefinition MateMessageRefused = new("SND-MATE-012", ErrorKind.Conflict, "This message id can't be used");

    /// <summary>SND-MATE-013: the receipts of the messages to the Mate can't be read or saved, so nothing was typed; they are never reset (issue 5668).</summary>
    public static readonly ErrorDefinition MateReceiptsInvalid = new("SND-MATE-013", ErrorKind.Unavailable, "The Mate's message receipts can't be used");

    /// <summary>SND-MATE-014: the place to read older messages before is not one in the Mate's transcript, or the transcript can't be read (issue 6039; fix: ask without 'before').</summary>
    public static readonly ErrorDefinition MatePlaceRefused = new("SND-MATE-014", ErrorKind.Conflict, "This place in the conversation can't be used");

    /// <summary>SND-MATE-015: no question to the Mate has that id (issue 6109).</summary>
    public static readonly ErrorDefinition MateAskNotFound = new("SND-MATE-015", ErrorKind.NotFound, "No such question to the Mate");

    /// <summary>SND-MATE-016: the question id was reused for another card or question, is too old, or was already answered with another text (issue 6109).</summary>
    public static readonly ErrorDefinition MateAskRefused = new("SND-MATE-016", ErrorKind.Conflict, "This question to the Mate can't be used or answered");

    private static ErrorDefinition[] EveryMate() => [MateNotRunning, MateStartFailed, MateForwarderDown, MateScanFailed, MateWatchBusy, MateCursorRefused, MateProgressInvalid, MateStandingUnknown,
        MateChatUnavailable, MateConversationChanged, MateAsking, MateMessageRefused, MateReceiptsInvalid, MatePlaceRefused, MateAskNotFound, MateAskRefused];
}

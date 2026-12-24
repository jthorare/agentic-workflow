using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-READY-001: the review readiness policy file is unreadable or invalid; the decision holds.</summary>
    public static readonly ErrorDefinition ReadyPolicyInvalid = new("SND-READY-001", ErrorKind.Invalid, "The review readiness policy is invalid");

    /// <summary>SND-READY-002: no project proof reader is registered yet (issue 5222, position 08); the decision holds.</summary>
    public static readonly ErrorDefinition ReadyProofUnavailable = new("SND-READY-002", ErrorKind.Unavailable, "No project proof reader is registered");

    /// <summary>SND-READY-003: no independent review receipt store is registered yet (issue 5222, position 03); the decision holds.</summary>
    public static readonly ErrorDefinition ReadyReceiptsUnavailable = new("SND-READY-003", ErrorKind.Unavailable, "No review receipt store is registered");

    /// <summary>SND-READY-004: the readiness decision record could not be written; the decision is still returned, as a hold.</summary>
    public static readonly ErrorDefinition ReadyRecordFailed = new("SND-READY-004", ErrorKind.Unavailable, "The readiness decision could not be recorded");

    /// <summary>SND-READY-005: the project proof was not read because its keys (the merge base or the diff) were unreadable; the decision holds.</summary>
    public static readonly ErrorDefinition ReadyProofNotRead = new("SND-READY-005", ErrorKind.Unavailable, "The project proof was not read: its merge base or diff is unreadable");

    /// <summary>SND-READY-006: a review receipt is written only by a session Sindri launched, under the session id the host reported for it.</summary>
    public static readonly ErrorDefinition ReadyReceiptRefused = new("SND-READY-006", ErrorKind.Forbidden, "Only a reviewer session Sindri launched may write a review receipt");

    /// <summary>SND-READY-007: the receipt's keys (merge base or diff) couldn't be read from the forge, so no receipt was written.</summary>
    public static readonly ErrorDefinition ReadyReceiptKeysUnreadable = new("SND-READY-007", ErrorKind.Unavailable, "The review receipt's merge base or diff couldn't be read");
}

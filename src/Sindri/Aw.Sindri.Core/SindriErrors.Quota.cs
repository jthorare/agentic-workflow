using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-QUOTA-001: spent plus held plus a new reservation would pass the daily cap (Boards PR 10). The stream does not start.</summary>
    public static readonly ErrorDefinition QuotaCapReached = new("SND-QUOTA-001", ErrorKind.Conflict, "The daily cap leaves no room for this stream (fix: wait for a running stream to settle, or raise the agent's dailyCapUsd)");

    /// <summary>SND-QUOTA-002: a usage reader could not say how much of an allotment is used, so the billing governor does not escalate (fails closed).</summary>
    public static readonly ErrorDefinition QuotaUnknown = new("SND-QUOTA-002", ErrorKind.Unavailable, "Usage could not be read, so the governor will not move to a paid stage (fix: sindri doctor; the next read may succeed)");

    /// <summary>SND-QUOTA-003: a reservation was asked for an amount that is not above zero.</summary>
    public static readonly ErrorDefinition QuotaReservationInvalid = new("SND-QUOTA-003", ErrorKind.Invalid, "A quota reservation holds an amount above zero");

    /// <summary>SND-QUOTA-004: an extra-usage answer names a launch that did not reach the cap today, or that ended.</summary>
    public static readonly ErrorDefinition ExtraUsageUnknown = new("SND-QUOTA-004", ErrorKind.NotFound, "This agent isn't waiting at the daily cap");
}

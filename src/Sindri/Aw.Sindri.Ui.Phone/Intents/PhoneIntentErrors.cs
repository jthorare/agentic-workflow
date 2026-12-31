using Aw.Kernel;
using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>Stable catalogue error definitions for headless intent marshaling, tunneling, and dispatch.</summary>
internal static class PhoneIntentErrors
{
    /// <summary>AW-INTENT-001: UTF-8 JSON payload is empty.</summary>
    internal static readonly ErrorDefinition PayloadEmpty = new("AW-INTENT-001", ErrorKind.Invalid, "Intent payload is empty.");

    /// <summary>AW-INTENT-002: UTF-8 JSON payload exceeds the 64 KB C ABI cap.</summary>
    internal static readonly ErrorDefinition PayloadTooLarge = new(
        "AW-INTENT-002",
        ErrorKind.Invalid,
        $"Intent payload exceeds the {IntentBridgeMarshaling.MaxPayloadBytes} byte limit.");

    /// <summary>AW-INTENT-003: UTF-8 JSON payload could not be decoded.</summary>
    internal static readonly ErrorDefinition InvalidJson = new("AW-INTENT-003", ErrorKind.Invalid, "Intent JSON payload is invalid.");

    /// <summary>AW-INTENT-004: decoded intent request is missing a required field.</summary>
    internal static readonly ErrorDefinition InvalidRequest = new("AW-INTENT-004", ErrorKind.Invalid, "Intent request is invalid.");

    /// <summary>AW-INTENT-005: response cannot fit within the 64 KB C ABI cap.</summary>
    internal static readonly ErrorDefinition ResponseTooLarge = new("AW-INTENT-005", ErrorKind.Invalid, "The response was too large to return.");

    /// <summary>AW-INTENT-006: no intent handler was registered.</summary>
    internal static readonly ErrorDefinition NoHandler = new("AW-INTENT-006", ErrorKind.Invalid, "Intent handler is not registered.");

    /// <summary>AW-INTENT-007: headless intent exceeded its connect or total deadline.</summary>
    internal static readonly ErrorDefinition Timeout = new("AW-INTENT-007", ErrorKind.Timeout, "Sindri took too long to respond.");

    /// <summary>AW-INTENT-008: headless intent was cancelled by the caller.</summary>
    internal static readonly ErrorDefinition Cancelled = new("AW-INTENT-008", ErrorKind.Unavailable, "That request was cancelled.");

    /// <summary>AW-INTENT-009: unexpected managed exception trapped at the C ABI boundary.</summary>
    internal static readonly ErrorDefinition InternalError = new("AW-INTENT-009", ErrorKind.Unavailable, "Something went wrong handling that request.");

    /// <summary>AW-INTENT-010: no computer is paired with Sindri.</summary>
    internal static readonly ErrorDefinition NoComputer = new("AW-INTENT-010", ErrorKind.NotFound, "No computer is paired with Sindri yet.");

    /// <summary>AW-INTENT-011: named or addressed computer was not found in the paired list.</summary>
    internal static readonly ErrorDefinition ComputerNotFound = new("AW-INTENT-011", ErrorKind.NotFound, "Couldn't find that paired computer.");

    /// <summary>AW-INTENT-012: one-shot SSH tunnel failed to connect.</summary>
    internal static readonly ErrorDefinition LinkFailed = new("AW-INTENT-012", ErrorKind.Unavailable, "Couldn't connect to that computer right now.");

    /// <summary>AW-INTENT-013: paired computer rejected the phone's key and must be re-paired.</summary>
    internal static readonly ErrorDefinition AuthRequired = new("AW-INTENT-013", ErrorKind.Forbidden, "Open Sindri to pair that computer again.");

    /// <summary>AW-INTENT-014: unrecognized intent name.</summary>
    internal static readonly ErrorDefinition UnknownIntent = new("AW-INTENT-014", ErrorKind.Invalid, "That Sindri action isn't supported yet.");

    /// <summary>AW-INTENT-015: target Needs You item or decision is no longer waiting.</summary>
    internal static readonly ErrorDefinition ItemGone = new("AW-INTENT-015", ErrorKind.NotFound, "That item is no longer waiting.");

    /// <summary>AW-INTENT-016: chosen option is not available on the target decision.</summary>
    internal static readonly ErrorDefinition InvalidChoice = new("AW-INTENT-016", ErrorKind.Invalid, "That choice isn't available for this item.");

    /// <summary>AW-INTENT-017: target row has no decision to answer.</summary>
    internal static readonly ErrorDefinition DecisionNotFound = new("AW-INTENT-017", ErrorKind.NotFound, "That item has no decision to answer.");

    /// <summary>AW-INTENT-018: target board could not be found or loaded.</summary>
    internal static readonly ErrorDefinition BoardNotFound = new("AW-INTENT-018", ErrorKind.NotFound, "Couldn't find that board.");

    /// <summary>AW-INTENT-019: intent runner was disposed before the call completed.</summary>
    internal static readonly ErrorDefinition Disposed = new("AW-INTENT-019", ErrorKind.Unavailable, "Intent runner is disposed.");

    /// <summary>Bundled decode errors for <see cref="BoundedJsonCodec"/>.</summary>
    internal static BoundedJsonErrors Bounded { get; } = new(PayloadEmpty, PayloadTooLarge, InvalidJson);
}

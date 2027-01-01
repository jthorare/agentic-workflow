using Aw.Kernel;

namespace Aw.Hooks.Core.Errors;

/// <summary>
/// The Hooks error catalogue (codes AW-HOOK-001..012).
/// </summary>
public static class HooksErrors
{
    /// <summary>AW-HOOK-001: CLI arguments failed validation.</summary>
    public static readonly ErrorDefinition InvalidArgs = new("AW-HOOK-001", ErrorKind.Invalid, "Invalid aw-hook arguments");

    /// <summary>AW-HOOK-002: unknown provider or hook event name.</summary>
    public static readonly ErrorDefinition UnknownProviderOrEvent = new("AW-HOOK-002", ErrorKind.Invalid, "Unknown provider or hook event");

    /// <summary>AW-HOOK-003: hook standard input could not be read.</summary>
    public static readonly ErrorDefinition UnreadableStdin = new("AW-HOOK-003", ErrorKind.Invalid, "Hook stdin could not be read");

    /// <summary>AW-HOOK-004: hook JSON payload failed parsing or exceeded depth limit.</summary>
    public static readonly ErrorDefinition JsonParseFailed = new("AW-HOOK-004", ErrorKind.Invalid, "Hook JSON payload failed validation");

    /// <summary>AW-HOOK-005: a hook handler faulted and was isolated.</summary>
    public static readonly ErrorDefinition HandlerFault = new("AW-HOOK-005", ErrorKind.Unavailable, "Hook handler faulted");

    /// <summary>AW-HOOK-006: a hook handler exceeded its watchdog timeout.</summary>
    public static readonly ErrorDefinition WatchdogTimeout = new("AW-HOOK-006", ErrorKind.Unavailable, "Hook handler timed out");

    /// <summary>AW-HOOK-007: the judge circuit breaker is open.</summary>
    public static readonly ErrorDefinition JudgeCircuitOpen = new("AW-HOOK-007", ErrorKind.Unavailable, "Judge circuit breaker is open");

    /// <summary>AW-HOOK-008: an identifier failed SafeId validation.</summary>
    public static readonly ErrorDefinition InvalidSafeId = new("AW-HOOK-008", ErrorKind.Invalid, "Identifier failed SafeId validation");

    /// <summary>AW-HOOK-009: the hook binary is missing in the sandbox.</summary>
    public static readonly ErrorDefinition SandboxBinaryMissing = new("AW-HOOK-009", ErrorKind.Unavailable, "Hook binary missing in sandbox");

    /// <summary>AW-HOOK-010: a provider hook configuration file is corrupt.</summary>
    public static readonly ErrorDefinition CorruptProviderConfig = new("AW-HOOK-010", ErrorKind.Invalid, "Provider hook config is corrupt");

    /// <summary>AW-HOOK-011: installing hooks failed for one or more providers.</summary>
    public static readonly ErrorDefinition PartialInstallFailure = new("AW-HOOK-011", ErrorKind.Unavailable, "Hook install failed for one or more providers");

    /// <summary>AW-HOOK-012: AW_HOOK_LEGACY is retired.</summary>
    public static readonly ErrorDefinition LegacyRetired = new("AW-HOOK-012", ErrorKind.Invalid, "AW_HOOK_LEGACY is retired");

    /// <summary>Every Hooks error, for <see cref="ErrorCatalogue.Validate"/>.</summary>
    public static IReadOnlyList<ErrorDefinition> All { get; } =
    [
        InvalidArgs, UnknownProviderOrEvent, UnreadableStdin, JsonParseFailed,
        HandlerFault, WatchdogTimeout, JudgeCircuitOpen, InvalidSafeId,
        SandboxBinaryMissing, CorruptProviderConfig, PartialInstallFailure, LegacyRetired,
    ];
}

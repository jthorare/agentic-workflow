using Aw.Kernel;

namespace Aw.Sindri.Contracts.Context;

/// <summary>Context errors a command can report before connecting, and the exit codes a client recognizes.</summary>
public static class ContextApiErrors
{
    /// <summary>The context query is invalid.</summary>
    public static readonly ErrorDefinition QueryInvalid = new("SND-CONTEXT-006", ErrorKind.Invalid, "The context query is invalid");

    /// <summary>The heavy-job lock stayed busy.</summary>
    public static readonly ErrorDefinition HeavyLockBusy = new("SND-CONTEXT-040", ErrorKind.Unavailable, "The heavy-job lock stayed busy");

    /// <summary>A sync stopped at its time cap; it goes on at the next one.</summary>
    public static readonly ErrorDefinition SyncCapped = new("SND-CONTEXT-059", ErrorKind.Unavailable, "A sync stopped at its time cap");

    /// <summary>A line of the pin list can't be read.</summary>
    public static readonly ErrorDefinition PinLineUnreadable = new("SND-CONTEXT-177", ErrorKind.Invalid, "A line of the pin list can't be read");

    /// <summary>A page action spec is invalid.</summary>
    public static readonly ErrorDefinition PageActionSpecInvalid = new("SND-CONTEXT-256", ErrorKind.Invalid, "A page action spec is invalid");

    /// <summary>The codes for which a context command exits 1. The engine catalogue is checked in ContextClientRulesTests.</summary>
    public static IReadOnlySet<string> Attention { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "SND-CONTEXT-003", "SND-CONTEXT-005", "SND-CONTEXT-006", "SND-CONTEXT-020", "SND-CONTEXT-030", "SND-CONTEXT-031",
        "SND-CONTEXT-032", "SND-CONTEXT-033", "SND-CONTEXT-034", "SND-CONTEXT-035", "SND-CONTEXT-036", "SND-CONTEXT-037",
        "SND-CONTEXT-038", "SND-CONTEXT-042", "SND-CONTEXT-043", "SND-CONTEXT-044", "SND-CONTEXT-045", "SND-CONTEXT-046",
        "SND-CONTEXT-047", "SND-CONTEXT-056", "SND-CONTEXT-058", "SND-CONTEXT-080", "SND-CONTEXT-081", "SND-CONTEXT-082",
        "SND-CONTEXT-102", "SND-CONTEXT-103", "SND-CONTEXT-104", "SND-CONTEXT-105", "SND-CONTEXT-110", "SND-CONTEXT-111",
        "SND-CONTEXT-120", "SND-CONTEXT-150", "SND-CONTEXT-151", "SND-CONTEXT-190", "SND-CONTEXT-191", "SND-CONTEXT-200",
        "SND-CONTEXT-250", "SND-CONTEXT-251", "SND-CONTEXT-257", "SND-CONTEXT-258", "SND-CONTEXT-262",
    };
}

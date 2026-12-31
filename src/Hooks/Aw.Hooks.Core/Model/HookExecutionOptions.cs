namespace Aw.Hooks.Core.Model;

/// <summary>Execution flags parsed from CLI arguments and process environment.</summary>
public sealed record HookExecutionOptions
{
    /// <summary>The four handlers dropped automatically in sandbox mode ('--sandbox' or 'AW_SANDBOX=1').</summary>
    public static IReadOnlyList<string> SandboxDroppedHandlers { get; } =
    [
        "external-write-guard",
        "record-teammate-name",
        "scope-gate",
        "send-gate",
    ];

    /// <summary>Target agent host provider.</summary>
    public required ProviderKind Provider { get; init; }

    /// <summary>Parsed event kind when known from CLI flags or verb.</summary>
    public HookEventKind? Event { get; init; }

    /// <summary>Explicit raw event name passed via '--event'.</summary>
    public string? ExplicitEventName { get; init; }

    /// <summary>When true ('--raw'), passes host stdin through unchanged (probe logging).</summary>
    public bool RawMode { get; init; }

    /// <summary>When true ('--sandbox' or 'AW_SANDBOX=1'), drops the four sandbox-exempt handlers.</summary>
    public bool SandboxMode { get; init; }

    /// <summary>Handler names excluded via '--exclude' or sandbox mode.</summary>
    public IReadOnlySet<string> ExcludedHandlers { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Explicit list of installed handlers when supplied by the provider.</summary>
    public IReadOnlySet<string>? Only { get; init; }

    /// <summary>Preserve the child exit code and both output streams for the hook-run wrapper.</summary>
    public bool CostWrapper { get; init; }

    /// <summary>Optional hook tag parsed from a trailing '# aw:&lt;name&gt;' owner marker.</summary>
    public string? HookTag { get; init; }

    /// <summary>Returns whether <paramref name="handlerName"/> is excluded for this invocation.</summary>
    /// <param name="handlerName">The handler name.</param>
    /// <returns>True when excluded.</returns>
    public bool IsExcluded(string handlerName) =>
        ExcludedHandlers.Contains(handlerName)
        || (SandboxMode && SandboxDroppedHandlers.Contains(handlerName, StringComparer.OrdinalIgnoreCase));
}

using Aw.Hooks.Core.Ids;

namespace Aw.Hooks.Core.Model;

/// <summary>Input fields for one 'hook-costs/&lt;sid&gt;.jsonl' cost record (schema v1).</summary>
public sealed record HookCostEntry
{
    /// <summary>Hook identifier (e.g. 'block-destructive' or 'sindri-tasks').</summary>
    public required string Hook { get; init; }

    /// <summary>Hook event wire name.</summary>
    public string? EventName { get; init; }

    /// <summary>Validated session identifier, or null when missing/invalid (writes to '_nosid.jsonl').</summary>
    public SafeId? SessionId { get; init; }

    /// <summary>Host provider.</summary>
    public required ProviderKind Provider { get; init; }

    /// <summary>Raw exit code of the hook before provider encoding.</summary>
    public int ExitCode { get; init; }

    /// <summary>Elapsed microseconds, or null when unknown.</summary>
    public long? ElapsedMicroseconds { get; init; }

    /// <summary>Byte count written to stdout by the hook.</summary>
    public long OutputBytes { get; init; }

    /// <summary>Byte count written to stderr by the hook.</summary>
    public long ErrorBytes { get; init; }

    /// <summary>Call correlation tag ('&lt;sid&gt;:&lt;pid&gt;:&lt;t0&gt;'), or null when disabled.</summary>
    public string? CallTag { get; init; }

    /// <summary>True when the hook was skipped by the budget gate ('"skip":1').</summary>
    public bool Skipped { get; init; }
}

using System.Diagnostics.CodeAnalysis;

namespace Aw.Sindri.Core.Billing;

/// <summary>
/// Record of a single proxied LLM API call persisted to <c lang="text">telemetry.db</c>.
/// Prompt and response bodies are never stored.
/// </summary>
[SuppressMessage("Aw.Analyzers", "AW1001", Justification = "Telemetry record mirrors raw string columns in telemetry.db.")]
public sealed record ProxyCallRecord(
    string RequestId,
    string LaunchId,
    string Provider,
    string Model,
    long InputTokens,
    long OutputTokens,
    long CacheReadTokens,
    long CacheWriteTokens,
    long CostMicroUsd,
    string? ReservationId,
    string? ErrorSummary,
    DateTimeOffset CreatedAt);

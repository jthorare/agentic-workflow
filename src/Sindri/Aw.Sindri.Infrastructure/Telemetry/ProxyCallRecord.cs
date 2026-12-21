namespace Aw.Sindri.Infrastructure.Telemetry;

/// <summary>
/// Record of a single proxied LLM API call persisted to <c lang="text">telemetry.db</c>.
/// Prompt and response bodies are never stored.
/// </summary>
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

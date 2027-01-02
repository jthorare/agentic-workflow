namespace Aw.Sindri.Contracts.Linear;

/// <summary>429 SND-LINEAR-012 of a write route: nothing was sent.</summary>
/// <param name="RetryAfter">When to try again.</param>
public sealed record LinearWriteRateLimited(DateTimeOffset RetryAfter) : LinearWriteOutcome;

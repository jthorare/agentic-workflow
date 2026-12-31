using Aw.Sindri.Contracts.Home.Http;

namespace Aw.Sindri.Contracts.Reviews.Http;

/// <summary>The decision, and whether this call added it to the private record (false when the same input was already recorded).</summary>
/// <param name="Decision">The decision.</param>
/// <param name="Recorded">Whether this call appended it.</param>
public sealed record GetReviewReadinessResponse(ReadinessDecision Decision, bool Recorded);

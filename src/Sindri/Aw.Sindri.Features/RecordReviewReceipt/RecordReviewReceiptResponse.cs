using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Features.RecordReviewReceipt;

/// <summary>The receipt Sindri built, and whether this call appended it (false when the same receipt was already there).</summary>
/// <param name="Receipt">The receipt.</param>
/// <param name="Recorded">Whether this call appended it.</param>
public sealed record RecordReviewReceiptResponse(ReviewReceipt Receipt, bool Recorded);

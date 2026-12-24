using Aw.Sindri.Core.Linear;

namespace Aw.Sindri.Infrastructure.Linear;

/// <summary>On-disk JSON model for <see cref="FileLinearTriageStore"/>.</summary>
internal sealed record StoredLinearTriageState(
    DateTimeOffset? OnCallBaselineAt = null,
    IReadOnlyList<LinearTriageRecord>? Decisions = null,
    IReadOnlyList<LinearTriageReceipt>? Receipts = null,
    IReadOnlyList<string>? SeenDeliveries = null);

using Aw.Sindri.Core.Digests;

namespace Aw.Sindri.Core.DigestPlans;

/// <summary>
/// What goes in a digest (issue 5255). It is delivered when something changed since the last one: a decision or failure no digest had yet, a failure that happened again, or a recovery.
/// Once it is delivered it lists every decision and failure still open, old ones too. Decisions that only kept waiting make no digest of their own.
/// </summary>
public static class DigestPlan
{
    /// <summary>The record made when the digest is first seen turned on: it delivers nothing, and leaves every open row to be new in the first digest.</summary>
    /// <param name="moment">Now, as its own due time.</param>
    /// <param name="open">What waits on the owner now.</param>
    /// <returns>The mark.</returns>
    public static DigestRecord Opened(DigestMoment moment, IReadOnlyList<DigestOpen> open) => throw new NotSupportedException();

    /// <summary>How a due time ends: a digest, or a mark when nothing changed.</summary>
    /// <param name="last">The record before it.</param>
    /// <param name="moment">The due time.</param>
    /// <param name="runs">What failed and recovered since <paramref name="last"/>.</param>
    /// <param name="open">What waits on the owner now.</param>
    /// <returns>The record; its digest is null when there is nothing to say.</returns>
    public static DigestRecord At(DigestRecord last, DigestMoment moment, DigestRuns runs, IReadOnlyList<DigestOpen> open) => throw new NotSupportedException();
}

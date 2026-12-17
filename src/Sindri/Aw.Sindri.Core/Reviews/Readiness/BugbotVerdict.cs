namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>
/// Reads an explicit clean bot verdict off a reading (issue 5222, D1). It counts only a review from an allowlisted bot account id,
/// submitted on the head, not dismissed, whose whole body matches a clean format. Green checks, resolved threads, silence, a
/// matching login or display name, or clean words quoted inside a longer warning never count.
/// </summary>
public static class BugbotVerdict
{
    /// <summary>Finds the clean verdict, or the hold that says why there is none.</summary>
    /// <param name="policy">The policy.</param>
    /// <param name="observation">The reading.</param>
    /// <returns>The evidence of a clean verdict, or a hold; exactly one is non-null.</returns>
    public static (BotVerdictEvidence? Clean, ReadinessHold? Hold) Evaluate(ReadinessPolicy policy, ObservedPull observation) =>
        throw new NotSupportedException("red: bot verdict");
}

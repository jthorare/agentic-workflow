namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>
/// Decides review readiness once, from one set of inputs (issue 5222, PR 2). Any input that is unreadable, incomplete, stale or
/// missing is a hold; ready means no hold at all. Pure: the same inputs always give the same decision.
/// </summary>
public static class ReviewReadiness
{
    /// <summary>Decides.</summary>
    /// <param name="inputs">The inputs.</param>
    /// <returns>The decision with its holds sorted by code.</returns>
    public static ReadinessDecision Decide(ReadinessInputs inputs) =>
        throw new NotSupportedException("red: readiness decision");
}

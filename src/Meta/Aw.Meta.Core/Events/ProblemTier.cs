namespace Aw.Meta.Core.Events;

/// <summary>The failure tiers: 1, 2-3 and 4+.</summary>
public static class ProblemTier
{
    /// <summary>The tier of a failure count.</summary>
    /// <param name="failures">Failures recorded for the problem.</param>
    /// <returns>"1", "2-3" or "4+".</returns>
    public static string Of(int failures) => failures >= 4 ? "4+" : failures >= 2 ? "2-3" : "1";
}

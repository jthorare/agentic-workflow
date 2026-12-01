namespace Aw.Context.Core.Concepts;

/// <summary>
/// Says whether two suggested concepts overlap and which fold into which (#2975).
/// Two concepts overlap when they share enough terms, or enough code files.
/// </summary>
public static class ConceptOverlap
{
    /// <summary>Whether two concepts overlap.</summary>
    /// <param name="a">One concept.</param>
    /// <param name="b">The other concept.</param>
    /// <param name="rules">The thresholds.</param>
    /// <returns>True when they share at least MinSharedTerms terms and TermShare of the smaller term set, or CodeShare of the smaller code-file set with MinCodeFiles files each.</returns>
    public static bool Overlaps(ConceptOverlapInput a, ConceptOverlapInput b, ConceptOverlapRules rules)
    {
        throw new NotSupportedException();
    }

    /// <summary>Groups the concepts that fold into a larger one.</summary>
    /// <param name="concepts">Every concept.</param>
    /// <param name="rules">The thresholds.</param>
    /// <returns>One entry per primary that has at least one twin. The largest unclaimed concept is a primary and takes every unclaimed concept that overlaps it; a twin never takes twins of its own, and a pin never folds.</returns>
    public static IReadOnlyList<ConceptTwins> Fold(IReadOnlyList<ConceptOverlapInput> concepts, ConceptOverlapRules rules)
    {
        throw new NotSupportedException();
    }
}

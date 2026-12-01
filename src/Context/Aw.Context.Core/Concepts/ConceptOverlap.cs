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
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        ArgumentNullException.ThrowIfNull(rules);
        return TermsOverlap(a, b, rules) || FilesOverlap(a, b, rules);
    }

    /// <summary>Groups the concepts that fold into a larger one.</summary>
    /// <param name="concepts">Every concept.</param>
    /// <param name="rules">The thresholds.</param>
    /// <returns>One entry per primary that has at least one twin. The largest unclaimed concept is a primary and takes every unclaimed concept that overlaps it; a twin never takes twins of its own, and a pin never folds.</returns>
    public static IReadOnlyList<ConceptTwins> Fold(IReadOnlyList<ConceptOverlapInput> concepts, ConceptOverlapRules rules)
    {
        ArgumentNullException.ThrowIfNull(concepts);
        ArgumentNullException.ThrowIfNull(rules);
        var unclaimed = concepts.Where(c => !c.Pinned).ToList();
        var bySize = unclaimed.OrderByDescending(c => c.CodeFiles.Count).ThenBy(c => c.Key, StringComparer.Ordinal).ToList();
        var claimed = new HashSet<string>(StringComparer.Ordinal);
        var folds = new List<ConceptTwins>();
        foreach (var primary in bySize.Where(p => !claimed.Contains(p.Key)))
        {
            _ = claimed.Add(primary.Key);
            var twins = unclaimed.Where(c => !claimed.Contains(c.Key) && Overlaps(primary, c, rules)).Select(c => c.Key).ToList();
            if (twins.Count == 0)
            {
                continue;
            }

            claimed.UnionWith(twins);
            folds.Add(new ConceptTwins(primary.Key, twins));
        }

        return folds;
    }

    private static bool TermsOverlap(ConceptOverlapInput a, ConceptOverlapInput b, ConceptOverlapRules rules)
    {
        var shared = Shared(a.Terms, b.Terms);
        return shared >= rules.MinSharedTerms && shared >= (rules.TermShare * Math.Min(a.Terms.Distinct(StringComparer.Ordinal).Count(), b.Terms.Distinct(StringComparer.Ordinal).Count())) - 1e-9;
    }

    private static bool FilesOverlap(ConceptOverlapInput a, ConceptOverlapInput b, ConceptOverlapRules rules)
    {
        var smaller = Math.Min(a.CodeFiles.Distinct(StringComparer.Ordinal).Count(), b.CodeFiles.Distinct(StringComparer.Ordinal).Count());
        return smaller >= rules.MinCodeFiles && Shared(a.CodeFiles, b.CodeFiles) >= (rules.CodeShare * smaller) - 1e-9;
    }

    private static int Shared(IReadOnlyList<string> left, IReadOnlyList<string> right)
    {
        var other = right.ToHashSet(StringComparer.Ordinal);
        return left.Distinct(StringComparer.Ordinal).Count(other.Contains);
    }
}

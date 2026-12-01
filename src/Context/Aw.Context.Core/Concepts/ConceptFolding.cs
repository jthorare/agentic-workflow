using Aw.Context.Core.Graph;
using Aw.Context.Core.WholeMap;

namespace Aw.Context.Core.Concepts;

/// <summary>Folds the suggested concepts of one graph that overlap into their largest twin (#2975).</summary>
internal static class ConceptFolding
{
    /// <summary>The concepts that stay in the list, and the twins each primary took.</summary>
    /// <param name="index">The graph's concept index.</param>
    /// <param name="pins">The pins the caller sees; a pin never folds. Null reads none.</param>
    /// <returns>The concepts without their twins (same order), and the twins by primary key in fold order.</returns>
    internal static (List<GraphNode> Kept, Dictionary<string, List<GraphNode>> TwinsOf) Apply(ConceptIndex index, PinSet? pins)
    {
        var inputs = index.Concepts.Select(n => new ConceptOverlapInput(n.Key.Value, ConceptTermsAttribute.Of(n), index.SortedCodeKeysOf(index.MembersOf(n.Key.Value)), pins?.IsPinned(n.Key) == true)).ToList();
        var folds = ConceptOverlap.Fold(inputs, ConceptOverlapRules.Default);
        var twinsOf = folds.ToDictionary(f => f.Primary, f => f.Twins.Select(k => index.Known[k]).ToList(), StringComparer.Ordinal);
        var folded = twinsOf.Values.SelectMany(t => t).Select(t => t.Key.Value).ToHashSet(StringComparer.Ordinal);
        return ([.. index.Concepts.Where(n => !folded.Contains(n.Key.Value))], twinsOf);
    }

    /// <summary>The member keys of a primary and its twins, each once, by kind then key like <see cref="ConceptIndex.MembersOf"/>.</summary>
    /// <param name="index">The graph's concept index.</param>
    /// <param name="primary">The kept concept's key.</param>
    /// <param name="twins">The twins folded into it, none for an unfolded concept.</param>
    /// <returns>The distinct member keys.</returns>
    internal static IReadOnlyList<string> Members(ConceptIndex index, string primary, IReadOnlyList<GraphNode> twins) =>
        twins.Count == 0
            ? index.MembersOf(primary)
            : [.. index.MembersOf(primary).Concat(twins.SelectMany(t => index.MembersOf(t.Key.Value))).Distinct(StringComparer.Ordinal)
                .OrderBy(m => index.Known[m].Key.Kind).ThenBy(m => m, StringComparer.Ordinal)];
}

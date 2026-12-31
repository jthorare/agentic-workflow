using Aw.Sindri.Contracts.Context;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Context.Concepts;

/// <summary>
/// Which suggested pages of each concept the owner has seen (pages spec §3.5), kept by concept key ("&lt;repo&gt;/&lt;concept id&gt;") as the page keys seen. The first read of a repo sets its
/// baseline (nothing is new); a later read counts the keys not seen (all of a concept new since then) and forgets the seen keys the concept no longer lists; opening the concept's Pages section marks
/// the keys it shows seen. A read in which no concept carries suggested pages (a server from before them, or none yet) leaves the store as it is.
/// </summary>
internal static class SuggestedPagesSeen
{
    /// <summary>What reading the concepts gives: the seen store to keep and, per concept id, how many suggested pages are new.</summary>
    /// <param name="Seen">The store to write back.</param>
    /// <param name="New">The count per concept id, only for concepts with some new.</param>
    internal sealed record Reading(IReadOnlyDictionary<string, IReadOnlyList<string>> Seen, IReadOnlyDictionary<string, int> New);

    /// <summary>The key of a concept in the store.</summary>
    /// <param name="repo">The repo.</param>
    /// <param name="conceptId">The concept's id.</param>
    /// <returns>"repo/concept id".</returns>
    internal static string KeyOf(string repo, string conceptId) => repo + "/" + conceptId;

    /// <summary>Reads the repo's concepts against the store.</summary>
    /// <param name="seen">The store as it is.</param>
    /// <param name="repo">The repo.</param>
    /// <param name="concepts">The concepts the server listed.</param>
    /// <returns>The store to keep and the new counts.</returns>
    internal static Reading Read(IReadOnlyDictionary<string, IReadOnlyList<string>> seen, string repo, IReadOnlyList<ContextConcept> concepts)
    {
        ArgumentNullException.ThrowIfNull(seen);
        ArgumentNullException.ThrowIfNull(concepts);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        if (!concepts.Any(static c => c.SuggestedPages is not null))
        {
            return new Reading(seen, counts);   // the server left suggestedPages out everywhere: an empty baseline here would flag every card once the server sends them
        }

        var next = new Dictionary<string, IReadOnlyList<string>>(seen, StringComparer.Ordinal);
        var prefix = KeyOf(repo, string.Empty);
        var baseline = !seen.Keys.Any(k => k.StartsWith(prefix, StringComparison.Ordinal));
        foreach (var concept in concepts)
        {
            var key = KeyOf(repo, concept.Id);
            var current = concept.SuggestedPages ?? [];
            if (!seen.TryGetValue(key, out var stored))
            {
                if (baseline)
                {
                    next[key] = current;   // the repo's first read: nothing is new
                    continue;
                }

                stored = [];   // a concept new since the repo's first read: all its suggested pages are new
            }

            var known = stored.ToHashSet(StringComparer.Ordinal);
            var listed = current.ToHashSet(StringComparer.Ordinal);
            var fresh = listed.Count(k => !known.Contains(k));
            if (fresh > 0)
            {
                counts[concept.Id] = fresh;
            }

            next[key] = [.. stored.Where(listed.Contains)];   // a key the concept no longer lists is forgotten; new ones wait until the section is opened
        }

        return new Reading(next, counts);
    }

    /// <summary>The store after the Pages section drew some of a concept's suggested pages.</summary>
    /// <param name="seen">The store as it is.</param>
    /// <param name="key">The concept's key in the store.</param>
    /// <param name="current">The suggested page keys the section draws now.</param>
    /// <returns>The store with the drawn keys added to the keys already seen, up to the per-concept cap.</returns>
    internal static IReadOnlyDictionary<string, IReadOnlyList<string>> Opened(IReadOnlyDictionary<string, IReadOnlyList<string>> seen, string key, IReadOnlyList<string> current)
    {
        ArgumentNullException.ThrowIfNull(seen);
        ArgumentNullException.ThrowIfNull(current);
        return new Dictionary<string, IReadOnlyList<string>>(seen, StringComparer.Ordinal) { [key] = [.. current.Concat(seen.TryGetValue(key, out var stored) ? stored : []).Distinct(StringComparer.Ordinal).Take(UiPreferences.MaxSeenPagesPerConcept)] };
    }

    /// <summary>How many of a card's suggested pages the store does not hold as seen.</summary>
    /// <param name="seen">The store.</param>
    /// <param name="key">The concept's key in the store.</param>
    /// <param name="cardKeys">The card's suggested page keys.</param>
    /// <returns>The count still unseen.</returns>
    internal static int Unseen(IReadOnlyDictionary<string, IReadOnlyList<string>> seen, string key, IReadOnlyList<string> cardKeys)
    {
        ArgumentNullException.ThrowIfNull(seen);
        ArgumentNullException.ThrowIfNull(cardKeys);
        var known = seen.TryGetValue(key, out var stored) ? stored.ToHashSet(StringComparer.Ordinal) : [];
        return cardKeys.Distinct(StringComparer.Ordinal).Count(k => !known.Contains(k));
    }
}

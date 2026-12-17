namespace Aw.Sindri.Core.Home;

/// <summary>What the read sources say of one decision in one pass, merged with what Home already knew of it (issue 5250).</summary>
/// <param name="Asks">The reports of the surfaces that ask for it now, in source order.</param>
/// <param name="Surfaces">Those surfaces and the held ones of every source that was not read, ordered.</param>
/// <param name="Facts">The decision's facts after this pass.</param>
/// <param name="Seen">Every fact value it ever had, this pass's included.</param>
/// <param name="News">True when a surface that asks gave a known fact a value the decision never had.</param>
/// <param name="AnsweredOn">The source that says the ask with <paramref name="Facts"/> is answered, or null.</param>
/// <param name="KeepWords">True when the row keeps its words: a source that was not read may have given them, and nothing is new.</param>
internal sealed record HomeDecisionRead(
    IReadOnlyList<HomeSighting> Asks,
    IReadOnlyList<HomeSurface> Surfaces,
    HomeDecisionFacts Facts,
    IReadOnlyList<string> Seen,
    bool News,
    string? AnsweredOn,
    bool KeepWords)
{
    /// <summary>How many fact values a decision remembers.</summary>
    internal const int MaxSeen = 32;

    /// <summary>Merges one pass's reports into what Home knew.</summary>
    /// <param name="before">The decision as Home holds it, or null for a new one.</param>
    /// <param name="seen">The reports of the sources that were read, in source order.</param>
    /// <param name="down">The sources that were not read.</param>
    /// <returns>The merged read.</returns>
    internal static HomeDecisionRead Of(HomeDecision? before, IReadOnlyList<HomeSighting> seen, IReadOnlySet<string> down)
    {
        var known = before?.Facts ?? HomeDecisionFacts.None;
        var had = before?.Seen ?? [];
        List<HomeSighting> asks = [.. seen.Where(static s => !s.Answered)];
        List<HomeSighting> answers = [.. seen.Where(static s => s.Answered)];

        // why: asks come first, so a new ask wins over a late answer to an older one; a surface that lags behind gives only values the decision had, so it never moves the facts back
        List<HomeSighting> all = [.. asks, .. answers];
        var facts = Merge(all.Where(s => s.Facts.Moved(known, had))).Over(known).Over(Merge(all));
        List<HomeSurface> kept = [.. (before?.Surfaces ?? []).Where(s => down.Contains(s.Source))];
        var news = asks.Exists(s => s.Facts.Moved(known, had));
        return new HomeDecisionRead(
            asks,
            Ordered([.. asks.Select(static s => s.Surface), .. kept]),
            facts,
            [.. had.Concat(known.Values()).Concat(all.SelectMany(static s => s.Facts.Values())).Distinct(StringComparer.Ordinal).TakeLast(MaxSeen)],
            news,
            answers.Find(a => !a.Facts.Conflicts(facts))?.Surface.Source,
            KeepWords: kept.Count > 0 && !news);
    }

    /// <summary>The surfaces once each, ordered by source and then ref.</summary>
    /// <param name="surfaces">The surfaces.</param>
    /// <returns>The ordered list.</returns>
    internal static IReadOnlyList<HomeSurface> Ordered(IEnumerable<HomeSurface> surfaces) =>
        [.. surfaces.Distinct().OrderBy(static s => s.Source, StringComparer.Ordinal).ThenBy(static s => s.Ref, StringComparer.Ordinal)];

    // The first known value of each fact.
    private static HomeDecisionFacts Merge(IEnumerable<HomeSighting> sightings) =>
        sightings.Aggregate(HomeDecisionFacts.None, static (facts, s) => facts.Over(s.Facts));
}

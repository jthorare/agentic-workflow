using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Home;

/// <summary>The one rule for a page of Home rows (home spec §8), shared by every <see cref="IHomeViewReader"/> so the real view and its fake page the same way.</summary>
public static class HomePaging
{
    /// <summary>The page size when a query asks for none (spec §8: the first page is 60 rows).</summary>
    public const int DefaultLimit = 60;

    /// <summary>The most rows a page holds.</summary>
    public const int MaxLimit = 200;

    /// <summary>
    /// Orders <paramref name="rows"/> (already ranked) by rank position and then id (ordinal), keeps those of the query's group and states, starts after the row named by its cursor
    /// (an unknown cursor starts at the top) and takes one page. The counts cover all of <paramref name="rows"/> the query's scope sees: a session's page and counts leave out other repos' rows.
    /// </summary>
    /// <param name="rows">Every row of the view.</param>
    /// <param name="query">What to read.</param>
    /// <returns>The page.</returns>
    public static HomePage Page(IReadOnlyList<HomeRow> rows, HomeQuery query) => PageOf(rows, query);

    /// <summary>
    /// Ranks <paramref name="rows"/> over <paramref name="edges"/> (<see cref="HomeRanker"/>: blocks, weight, since rank and position all computed here, the stored rank ignored) and then pages them
    /// like <see cref="Page(IReadOnlyList{HomeRow}, HomeQuery)"/>. The rank covers every row, so a session's cut never changes a row's blocks number.
    /// </summary>
    /// <param name="rows">Every row of the view.</param>
    /// <param name="edges">Every edge of the link view.</param>
    /// <param name="query">What to read.</param>
    /// <returns>The page.</returns>
    public static HomePage Page(IReadOnlyList<HomeRow> rows, IReadOnlyList<HomeEdge> edges, HomeQuery query) => Page(rows, edges, query, HomeWeights.Default);

    /// <summary>Ranks like <see cref="Page(IReadOnlyList{HomeRow}, IReadOnlyList{HomeEdge}, HomeQuery)"/> with the owner's weights (profile keys 'home.rank.weights.*').</summary>
    /// <param name="rows">Every row of the view.</param>
    /// <param name="edges">Every edge of the link view.</param>
    /// <param name="query">What to read.</param>
    /// <param name="weights">The reason weights.</param>
    /// <returns>The page.</returns>
    public static HomePage Page(IReadOnlyList<HomeRow> rows, IReadOnlyList<HomeEdge> edges, HomeQuery query, HomeWeights weights)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(edges);
        ArgumentNullException.ThrowIfNull(weights);
        return PageOf(HomeRanker.Compute(rows, edges, weights), query);
    }

    /// <summary>The row under <paramref name="id"/> as <see cref="Page(IReadOnlyList{HomeRow}, IReadOnlyList{HomeEdge}, HomeQuery)"/> ranks it, so the explain of a row agrees with the list.</summary>
    /// <param name="rows">Every row of the view.</param>
    /// <param name="edges">Every edge of the link view.</param>
    /// <param name="id">The row's id.</param>
    /// <returns>The ranked row, or null when no row has that id.</returns>
    public static HomeRow? Ranked(IReadOnlyList<HomeRow> rows, IReadOnlyList<HomeEdge> edges, HomeRowId id) => Ranked(rows, edges, id, HomeWeights.Default);

    /// <summary>The row under <paramref name="id"/> as <see cref="Page(IReadOnlyList{HomeRow}, IReadOnlyList{HomeEdge}, HomeQuery, HomeWeights)"/> ranks it.</summary>
    /// <param name="rows">Every row of the view.</param>
    /// <param name="edges">Every edge of the link view.</param>
    /// <param name="id">The row's id.</param>
    /// <param name="weights">The reason weights.</param>
    /// <returns>The ranked row, or null when no row has that id.</returns>
    public static HomeRow? Ranked(IReadOnlyList<HomeRow> rows, IReadOnlyList<HomeEdge> edges, HomeRowId id, HomeWeights weights)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(edges);
        ArgumentNullException.ThrowIfNull(weights);
        return HomeRanker.Compute(rows, edges, weights).FirstOrDefault(r => string.Equals(r.Id.Value, id.Value, StringComparison.Ordinal));
    }

    private static HomePage PageOf(IReadOnlyList<HomeRow> rows, HomeQuery query)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(query);
        if (query.Scope is { } scope)
        {
            rows = [.. rows.Where(scope.Sees)];
        }

        var counts = new HomeCounts(
            rows.Count(static r => r is { State: HomeState.Open, Group: HomeGroup.NeedsYou }),
            rows.Count(static r => r is { State: HomeState.Open, Group: HomeGroup.Moving }),
            rows.Count(static r => r.State == HomeState.Snoozed),
            rows.Count(static r => r.State == HomeState.Done));
        var ordered = rows
            .Where(r => (query.Group is null || r.Group == query.Group) && query.States.Contains(r.State))
            .OrderBy(static r => r.Rank.Position)
            .ThenBy(static r => r.Id.Value, StringComparer.Ordinal)
            .ToList();
        var start = query.After is null ? 0 : ordered.FindIndex(r => string.Equals(r.Id.Value, query.After, StringComparison.Ordinal)) + 1;
        var limit = query.Limit <= 0 ? DefaultLimit : Math.Min(query.Limit, MaxLimit);
        var page = ordered.Skip(start).Take(limit).ToList();
        var more = start + page.Count < ordered.Count;
        return new HomePage(page, counts, more ? page[^1].Id.Value : null);
    }
}

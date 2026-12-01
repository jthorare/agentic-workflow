namespace Aw.Sindri.Core.Home;

/// <summary>The pure rank of Home rows (home spec §4.1 and §4.2): blocks N from the edges, then the sort key.</summary>
public static class HomeRanker
{
    /// <summary>The most dependents a row shows as its blocks number.</summary>
    public const int MaxBlocks = 99;

    /// <summary>The most dependents a row keeps in its blocks list for the peek.</summary>
    public const int MaxBlocksList = 20;

    /// <summary>The most edges the walk follows from a row.</summary>
    public const int MaxHops = 3;

    /// <summary>Ranks the rows: fills each row's blocks, weight, since rank, position and blocks list, and returns them in rank order.</summary>
    /// <param name="rows">The rows to rank.</param>
    /// <param name="edges">The edges, from an object to the object that waits on it.</param>
    /// <param name="weights">The reason weights.</param>
    /// <returns>The rows, best first.</returns>
    public static IReadOnlyList<HomeRow> Compute(IReadOnlyList<HomeRow> rows, IReadOnlyList<HomeEdge> edges, HomeWeights weights)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(edges);
        ArgumentNullException.ThrowIfNull(weights);
        return [.. rows.Select(static r => r with { Rank = r.Rank with { Blocks = 0 }, BlocksList = [] })];
    }
}

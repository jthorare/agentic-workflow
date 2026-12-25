namespace Aw.CodeIndex.Core.Model;

/// <summary>How the call sites of an index resolved.</summary>
/// <param name="Unresolved">The share of call sites that resolved to nothing.</param>
/// <param name="Ambiguous">The share that stayed ambiguous.</param>
public sealed record EdgeShares(double Unresolved, double Ambiguous)
{
    /// <summary>The shares of a resolve's edges: a call site is one source, name, kind and line, whatever its candidates.</summary>
    /// <param name="edges">The edges.</param>
    public static EdgeShares Of(IReadOnlyList<EdgeRecord> edges)
    {
        ArgumentNullException.ThrowIfNull(edges);
        var sites = edges.GroupBy(e => (e.Source, e.TargetName, e.Kind, e.Line)).ToList();
        return sites.Count == 0
            ? new EdgeShares(0, 0)
            : new EdgeShares(
                sites.Count(g => g.All(e => e.Confidence == Confidence.Unresolved)) / (double)sites.Count,
                sites.Count(g => g.Any(e => e.Confidence == Confidence.Ambiguous)) / (double)sites.Count);
    }
}

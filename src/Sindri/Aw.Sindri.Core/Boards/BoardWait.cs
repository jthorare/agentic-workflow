namespace Aw.Sindri.Core.Boards;

/// <summary>Waits of one kind.</summary>
/// <param name="Count">How many.</param>
/// <param name="MedianSeconds">The median; null with no wait.</param>
/// <param name="LongestSeconds">The longest; null with no wait.</param>
public sealed record BoardWait(int Count, long? MedianSeconds, long? LongestSeconds)
{
    /// <summary>The count, median and longest of <paramref name="waits"/>.</summary>
    /// <param name="waits">The waits.</param>
    /// <returns>The numbers.</returns>
    public static BoardWait Of(IEnumerable<TimeSpan> waits)
    {
        var sorted = waits.Select(static w => (long)w.TotalSeconds).Order().ToList();
        return sorted.Count == 0
            ? new BoardWait(0, MedianSeconds: null, LongestSeconds: null)
            : new BoardWait(sorted.Count, (sorted[(sorted.Count - 1) / 2] + sorted[sorted.Count / 2]) / 2, sorted[^1]);
    }
}

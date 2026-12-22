namespace Aw.Sindri.Core.Launches;

/// <summary>
/// How a session's tokens count against a run's budget (#5511 PR 5): fresh input and output count in full, and the part of the input served from the prompt cache counts at a tenth,
/// the price ratio the providers charge. Cache reads at nothing let a long cached session run unbudgeted; at full weight they trip a budget a cheap session never nears. Pure.
/// </summary>
public static class CacheReadWeight
{
    /// <summary>What a cache read counts for, as a fraction of a fresh input token.</summary>
    public const decimal Factor = 0.10m;

    /// <summary>The weighted token count of one usage sample.</summary>
    /// <param name="inputTokens">Input tokens, cache reads included.</param>
    /// <param name="outputTokens">Output tokens.</param>
    /// <param name="cacheReadTokens">The part of the input served from the cache; null or negative is none, and more than the input is the input.</param>
    /// <returns>Fresh input plus output plus a tenth (rounded up) of the cache reads.</returns>
    public static long Weighted(long inputTokens, long outputTokens, long? cacheReadTokens)
    {
        var cached = Math.Clamp(cacheReadTokens ?? 0, 0, Math.Max(inputTokens, 0));
        return Math.Max(inputTokens - cached, 0) + Math.Max(outputTokens, 0) + (long)Math.Ceiling(cached * Factor);
    }
}

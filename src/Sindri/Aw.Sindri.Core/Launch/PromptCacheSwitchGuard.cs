namespace Aw.Sindri.Core.Launch;

/// <summary>
/// Holds a session on its model while a switch would throw away a warm prompt cache (#5511 PR 5): once <see cref="DefaultMinTokens"/> tokens of the prefix are cached, a move to a cheaper model
/// re-bills the whole prefix at the new model's full input price and the saving never comes back. A move up is never held, because a risk floor must win. Pure.
/// </summary>
public static class PromptCacheSwitchGuard
{
    /// <summary>The cached prefix, in tokens, from which a downgrade is held.</summary>
    public const long DefaultMinTokens = 50_000;

    /// <summary>Whether a switch from a model to another is held.</summary>
    /// <param name="cacheReadTokens">The tokens of the last sample served from the cache.</param>
    /// <param name="currentOrder">The running model's place in its agent's cheapest-first order.</param>
    /// <param name="candidateOrder">The candidate's place in that order.</param>
    /// <param name="minTokens">The cached prefix from which a downgrade is held.</param>
    /// <returns>True when the candidate is cheaper than the running model and the cached prefix is at or above <paramref name="minTokens"/>.</returns>
    public static bool Holds(long cacheReadTokens, int currentOrder, int candidateOrder, long minTokens = DefaultMinTokens) =>
        candidateOrder < currentOrder && cacheReadTokens >= minTokens;
}

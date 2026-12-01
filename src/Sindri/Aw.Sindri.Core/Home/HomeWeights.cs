namespace Aw.Sindri.Core.Home;

/// <summary>The reason weight of each Home row kind (home spec §4.2): the second key of the sort, after blocks. The defaults are the spec's; a profile key can override one kind (PR-5).</summary>
public sealed class HomeWeights
{
    private readonly IReadOnlyDictionary<HomeKind, int> _overrides;

    /// <summary>Creates weights with some kinds overridden.</summary>
    /// <param name="overrides">The kinds whose weight differs from the default.</param>
    public HomeWeights(IReadOnlyDictionary<HomeKind, int> overrides)
    {
        ArgumentNullException.ThrowIfNull(overrides);
        _overrides = overrides;
    }

    /// <summary>The spec's weights, no override.</summary>
    public static HomeWeights Default { get; } = new(new Dictionary<HomeKind, int>());

    /// <summary>The weight of one kind.</summary>
    /// <param name="kind">The row kind.</param>
    /// <returns>The overridden weight, or the spec's default.</returns>
    public int Of(HomeKind kind) => _overrides.TryGetValue(kind, out var weight) ? weight : DefaultOf(kind);

    private static int DefaultOf(HomeKind kind) => kind switch
    {
        HomeKind.AgentAsking or HomeKind.Question or HomeKind.Decision => 6,
        HomeKind.ReviewRequested or HomeKind.ReviewNewCommits or HomeKind.PrReadyMerge => 5,
        HomeKind.IssueAssigned or HomeKind.TodoDue => 3,
        HomeKind.System => 2,
        HomeKind.RunFailed or HomeKind.AgentLimited or HomeKind.LaneRecycle or HomeKind.Mention or HomeKind.Dm or HomeKind.ThreadReply or HomeKind.Keyword => 4,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, message: null),
    };
}

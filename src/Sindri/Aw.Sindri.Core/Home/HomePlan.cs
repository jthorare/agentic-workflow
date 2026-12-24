using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Home;

/// <summary>What one collector pass writes (home spec §3.1): the rows to raise, the rows that changed and the rows to clear. Each becomes one 'home.row.*' event.</summary>
/// <param name="Raised">Rows the source has and Home does not.</param>
/// <param name="Changed">Rows whose why chip, waits-on, actions or links moved, each at its next version.</param>
/// <param name="Cleared">Rows Home holds whose trigger stopped holding.</param>
public sealed record HomePlan(IReadOnlyList<HomeRaise> Raised, IReadOnlyList<HomeRaise> Changed, IReadOnlyList<HomeRowId> Cleared)
{
    /// <summary>Rows a surface says are answered: each becomes done (issue 5250). Written after its change.</summary>
    public IReadOnlyList<HomeSettle> Settled { get; init; } = [];

    /// <summary>Answered rows whose facts moved while a surface asks again: each opens again (issue 5250). Written before its change.</summary>
    public IReadOnlyList<HomeSettle> Reopened { get; init; } = [];

    /// <summary>Snoozed rows whose time came, or whose facts moved while they slept: each is open again (issue 5251). Written before its change.</summary>
    public IReadOnlyList<HomeSettle> Woke { get; init; } = [];

    /// <summary>True when the pass writes nothing.</summary>
    public bool IsEmpty => Raised.Count == 0 && Changed.Count == 0 && Cleared.Count == 0 && Settled.Count == 0 && Reopened.Count == 0 && Woke.Count == 0;
}

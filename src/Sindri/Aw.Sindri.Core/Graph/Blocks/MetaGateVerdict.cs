namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>aw-meta's answer to a <see cref="MetaGateAsk"/>, read from its '--json' output.</summary>
/// <param name="Outcome">How it ended.</param>
/// <param name="Team">The team that answered; null for <see cref="MetaGateOutcome.NoTeam"/>.</param>
/// <param name="Detail">One plain line: what aw-meta decided, or why no team answered.</param>
/// <param name="Checks">The merge checks or the gate steps, in aw-meta's order; empty for no team.</param>
/// <param name="Sha">The sha main moved to after a merge; null otherwise.</param>
public sealed record MetaGateVerdict(MetaGateOutcome Outcome, string? Team, string Detail, IReadOnlyList<MetaGateCheck> Checks, string? Sha = null)
{
    /// <summary>The answer when no team gates the repo.</summary>
    /// <param name="why">Why, in plain words.</param>
    /// <returns>The verdict.</returns>
    public static MetaGateVerdict NoTeam(string why) => new(MetaGateOutcome.NoTeam, Team: null, why, []);
}

namespace Aw.Sindri.Core.Home;

/// <summary>The live aw-meta teams on this box (issue 5471), read from 'aw-meta team-list --json'.</summary>
/// <param name="Outcome">Where the list came from (<see cref="MetaReadOutcome.Cli"/>), or why there is none (<see cref="MetaReadOutcome.NotSetUp"/> or <see cref="MetaReadOutcome.Unavailable"/>).</param>
/// <param name="Teams">The names of the live teams, in the order aw-meta listed them; empty when none are live or nothing was read.</param>
/// <param name="Problem">Why the list could not be read or aw-meta is not set up; null when <paramref name="Outcome"/> is <see cref="MetaReadOutcome.Cli"/>.</param>
public sealed record MetaTeamsRead(MetaReadOutcome Outcome, IReadOnlyList<string> Teams, string? Problem = null)
{
    /// <summary>An empty read with an outcome and the reason.</summary>
    /// <param name="outcome"><see cref="MetaReadOutcome.Unavailable"/> or <see cref="MetaReadOutcome.NotSetUp"/>.</param>
    /// <param name="problem">Why.</param>
    /// <returns>The read.</returns>
    public static MetaTeamsRead Empty(MetaReadOutcome outcome, string problem) => new(outcome, [], problem);
}

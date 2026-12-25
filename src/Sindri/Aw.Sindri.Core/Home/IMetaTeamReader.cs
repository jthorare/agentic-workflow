namespace Aw.Sindri.Core.Home;

/// <summary>
/// Reads the box's aw-meta team, read-only (home spec §3.3, §8; Boards D12). <see cref="Read"/> runs 'lanes-context', 'status', 'usage' and 'team-list', each with
/// --json. <see cref="ReadBoard"/> and <see cref="ReadPrGate"/> read the team's meta.db opened read-only, and the program when the db can't be used. It never runs
/// merge-run, gate-run or lane-recycle, and never writes meta.db.
/// </summary>
public interface IMetaTeamReader
{
    /// <summary>One read of every command. Exit 1 (attention) still parses; a missing program, another exit code or JSON that does not parse makes the read unavailable; a missing program or a box with no team is <see cref="MetaTeamRead.NotSetUp"/> as well.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The read; <see cref="MetaTeamRead.Unavailable"/> says why when there is no team to read.</returns>
    public ValueTask<MetaTeamRead> Read(CancellationToken cancellationToken);

    /// <summary>The owner's open questions, the newest answered ones, the unsettled lane mail and the newest events of one team. A team that fails <see cref="MetaQueryRules.TeamProblem"/> is refused before anything is opened.</summary>
    /// <param name="team">The team, or null for the one aw-meta selects (the legacy flat layout included); <see cref="MetaBoardRead.Team"/> then names it.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The read.</returns>
    public ValueTask<MetaBoardRead> ReadBoard(string? team, CancellationToken cancellationToken);

    /// <summary>Where one pull request stands in a team's merge path. A bad team or a number of 0 or less is refused before anything is opened.</summary>
    /// <param name="team">The team, or null for the legacy flat layout.</param>
    /// <param name="pr">The pull request number.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The read.</returns>
    public ValueTask<MetaPrGate> ReadPrGate(string? team, int pr, CancellationToken cancellationToken);

    /// <summary>The live teams on this box from 'team-list --json' (issue 5471). A missing program or an empty team list is <see cref="MetaReadOutcome.NotSetUp"/>; a failed command or unreadable JSON is <see cref="MetaReadOutcome.Unavailable"/>.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The live team names, or why none could be read.</returns>
    public ValueTask<MetaTeamsRead> ReadLiveTeams(CancellationToken cancellationToken);
}

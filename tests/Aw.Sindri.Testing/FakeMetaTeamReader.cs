using Aw.Sindri.Core.Home;

namespace Aw.Sindri.Testing;

/// <summary>The aw-meta team in memory (<see cref="IMetaTeamReader"/>): answers each read with the team a test set. Passes <see cref="MetaTeamReaderContract"/>.</summary>
/// <param name="team">The first answer.</param>
public sealed class FakeMetaTeamReader(MetaTeamRead team) : IMetaTeamReader
{
    /// <summary>Gets or sets what the next read answers.</summary>
    public MetaTeamRead Team { get; set; } = team;

    /// <summary>Gets how many reads were made.</summary>
    public int Reads { get; private set; }

    /// <summary>Gets or sets what a board read answers, for any valid team. The answer's Team is the one asked for; a read that names none answers with the Team set here, as aw-meta's own pick. When it has a Team, a read that names another one answers from <see cref="Boards"/>.</summary>
    public MetaBoardRead Board { get; set; } = MetaBoardRead.Empty(team: null, MetaReadOutcome.Unavailable, "no aw-meta");

    /// <summary>Gets what a board read that names a team answers when <see cref="Board"/> is another team's; a team not in it can't be read.</summary>
    public IDictionary<string, MetaBoardRead> Boards { get; } = new Dictionary<string, MetaBoardRead>(StringComparer.Ordinal);

    /// <summary>Gets or sets the live teams <see cref="ReadLiveTeams"/> reports; null derives a single live team (or failure) from <see cref="Board"/>.</summary>
    public IReadOnlyList<string>? LiveTeams { get; set; }

    /// <summary>Gets the gates a pull request gate read answers, by number; a number not in it reads as no gate.</summary>
    public IDictionary<int, MetaPrGate> Gates { get; } = new Dictionary<int, MetaPrGate>();

    /// <summary>Gets how many board and gate reads got past the input checks.</summary>
    public int BoardReads { get; private set; }

    /// <inheritdoc />
    public ValueTask<MetaTeamRead> Read(CancellationToken cancellationToken)
    {
        Reads++;
        return ValueTask.FromResult(Team);
    }

    /// <inheritdoc />
    public ValueTask<MetaBoardRead> ReadBoard(string? team, CancellationToken cancellationToken)
    {
        if (MetaQueryRules.TeamProblem(team) is { } refused)
        {
            return ValueTask.FromResult(MetaBoardRead.Empty(team, MetaReadOutcome.Refused, refused));
        }

        BoardReads++;
        if (team is not null && Boards.TryGetValue(team, out var other))
        {
            return ValueTask.FromResult(other with { Team = team });
        }

        if (team is null || Board.Team is null || string.Equals(team, Board.Team, StringComparison.Ordinal))
        {
            return ValueTask.FromResult(Board with { Team = team ?? Board.Team });
        }

        return ValueTask.FromResult(MetaBoardRead.Empty(team, MetaReadOutcome.Unavailable, "no meta.db of that team"));
    }

    /// <inheritdoc />
    public ValueTask<MetaPrGate> ReadPrGate(string? team, int pr, CancellationToken cancellationToken)
    {
        if ((MetaQueryRules.TeamProblem(team) ?? MetaQueryRules.PrProblem(pr)) is { } refused)
        {
            return ValueTask.FromResult(MetaPrGate.Empty(pr, team, MetaReadOutcome.Refused, refused));
        }

        BoardReads++;
        return ValueTask.FromResult(Gates.TryGetValue(pr, out var gate) ? gate with { Team = team } : MetaPrGate.Empty(pr, team, Board.Outcome, Board.Problem));
    }

    /// <inheritdoc />
    public ValueTask<MetaTeamsRead> ReadLiveTeams(CancellationToken cancellationToken)
    {
        if (LiveTeams is { } teams)
        {
            return ValueTask.FromResult(new MetaTeamsRead(MetaReadOutcome.Cli, teams));
        }

        if (Board.Outcome is MetaReadOutcome.Unavailable or MetaReadOutcome.Refused or MetaReadOutcome.NotSetUp)
        {
            return ValueTask.FromResult(MetaTeamsRead.Empty(Board.Outcome, Board.Problem ?? "aw-meta could not be read"));
        }

        return ValueTask.FromResult(string.IsNullOrEmpty(Board.Team)
            ? MetaTeamsRead.Empty(MetaReadOutcome.Unavailable, "aw-meta did not say which team it read")
            : new MetaTeamsRead(MetaReadOutcome.Cli, [Board.Team]));
    }
}

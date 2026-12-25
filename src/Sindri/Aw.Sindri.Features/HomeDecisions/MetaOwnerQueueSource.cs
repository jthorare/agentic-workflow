using System.Globalization;
using System.Runtime.InteropServices;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>
/// The 'aw-meta-owner' source (issue 5250, issue 4918, issue 5471): the questions lanes asked the owner through aw-meta, read-only (each live team's meta.db, or
/// 'aw-meta owner --json --all'). It reads every live team from 'aw-meta team-list --json', and keys each question and alert by that team's name. A question Home
/// holds is reported as answered when aw-meta has an answer for it; one aw-meta no longer lists at all is only not reported. Of every stopped or unselected team Home
/// holds a question of, it reads only the answers to those questions: their other questions are not reported, and when such a team can't be read its questions stay
/// as they are. Legacy rows keyed under 'meta:default/' settle when a live team answered the same ask, or clear once every live team is read cleanly. The facts
/// version is when the question was asked. When aw-meta is missing or has no team, the source is not set up and not a failed read.
/// </summary>
/// <param name="team">Reads aw-meta.</param>
/// <param name="scrubber">Scrubs aw-meta's text before it reaches a row.</param>
internal sealed class MetaOwnerQueueSource(IMetaTeamReader team, ITextScrubber scrubber) : IHomeDecisionSource
{
    /// <summary>The source's name.</summary>
    internal const string SourceName = "aw-meta-owner";

    /// <summary>The 'asking' reason weight (home spec §4.2 defaults).</summary>
    internal const int Weight = 6;

    /// <summary>The weight of a health alert (home spec §4.2: below 'asking').</summary>
    internal const int AlertWeight = 4;

    /// <summary>The longest question a title carries.</summary>
    internal const int TitleChars = 160;

    // The team name keys carried before issue 5471 put each team's own name in the key.
    private const string LegacyTeam = "default";

    public string Name => SourceName;

    public async ValueTask<HomeSourceResult> Read(IReadOnlyList<HomeRow> held, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var live = await team.ReadLiveTeams(cancellationToken).ConfigureAwait(false);
        if (IsFailure(live.Outcome))
        {
            return FailedList(live);
        }

        string[] teams = [.. live.Teams.Distinct(StringComparer.Ordinal)];
        var (sightings, prefixes, readTeams, failure) = await ReadAll(teams, held, now, cancellationToken).ConfigureAwait(false);
        if (teams.Length > 0 && readTeams.Count == 0)
        {
            return HomeSourceResult.Failed(SourceName, failure ?? "aw-meta could not be read");
        }

        var attempted = new HashSet<string>(teams, StringComparer.Ordinal);
        sightings.AddRange(await AnsweredElsewhere(held, attempted, cancellationToken).ConfigureAwait(false));
        if (CanClearLegacy(readTeams, teams.Length, held))
        {
            prefixes.Add(HomeDecisionIdentity.MetaTeam(LegacyTeam));
        }

        return new HomeSourceResult(SourceRead(prefixes), sightings);
    }

    private static bool IsFailure(MetaReadOutcome outcome) =>
        outcome is MetaReadOutcome.Unavailable or MetaReadOutcome.Refused or MetaReadOutcome.NotSetUp;

    private HomeSourceResult FailedList(MetaTeamsRead live)
    {
        var reason = SafeText.Clean(scrubber, live.Problem ?? "aw-meta could not be read", TitleChars);
        return live.Outcome == MetaReadOutcome.NotSetUp ? HomeSourceResult.NotSetUp(SourceName, reason) : HomeSourceResult.Failed(SourceName, reason);
    }

    private async ValueTask<(List<HomeSighting> Sightings, List<string> Prefixes, HashSet<string> ReadTeams, string? Failure)> ReadAll(
        string[] teams, IReadOnlyList<HomeRow> held, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var sightings = new List<HomeSighting>();
        var prefixes = new List<string>();
        var readTeams = new HashSet<string>(StringComparer.Ordinal);
        string? failure = null;
        foreach (var raw in teams)
        {
            var one = await ReadOne(raw, held, now, cancellationToken).ConfigureAwait(false);
            if (one is { Team: { } name, Prefix: { } prefix })
            {
                _ = readTeams.Add(name);
                prefixes.Add(prefix);
                sightings.AddRange(one.Sightings);
            }
            else
            {
                failure ??= one.Problem;
            }
        }

        return (sightings, prefixes, readTeams, failure);
    }

    private async ValueTask<TeamRead> ReadOne(string raw, IReadOnlyList<HomeRow> held, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (MetaQueryRules.TeamProblem(raw) is { } rawProblem)
        {
            return TeamRead.Failed(RefusedTeam(rawProblem));
        }

        var board = await team.ReadBoard(raw, cancellationToken).ConfigureAwait(false);
        if (IsFailure(board.Outcome))
        {
            return TeamRead.Failed(SafeText.Clean(scrubber, board.Problem ?? "aw-meta could not be read", TitleChars));
        }

        if (string.IsNullOrEmpty(board.Team))
        {
            return TeamRead.Failed("aw-meta did not say which team it read");
        }

        if (MetaQueryRules.TeamProblem(board.Team) is { } teamProblem)
        {
            return TeamRead.Failed(RefusedTeam(teamProblem));   // why: the name goes into every key and into the aw-meta command line
        }

        return SightingsOf(board.Team, board, held, now);
    }

    private TeamRead SightingsOf(string name, MetaBoardRead board, IReadOnlyList<HomeRow> held, DateTimeOffset now)
    {
        // why: only a read of meta.db carries the event log; a read through the program has no events, so it says nothing about the alerts and must not clear them
        var alerts = board.Outcome == MetaReadOutcome.Database ? MetaHealthAlerts.Open([.. board.AlertEvents.Concat(board.Events).DistinctBy(static e => e.Id)]).Select(a => AlertSighting(name, a, now)) : [];
        var prefix = board.Outcome == MetaReadOutcome.Database ? HomeDecisionIdentity.MetaTeam(name) : HomeDecisionIdentity.MetaTeam(name) + "q";
        var includeLegacy = !string.Equals(name, LegacyTeam, StringComparison.Ordinal);
        var answered = held.SelectMany(h => Answered(h, name, board.AnsweredQuestions, includeLegacy));
        return new TeamRead(name, prefix, [.. board.OwnerQuestions.Where(static q => q.Number > 0).Select(q => Sighting(name, q, now)), .. alerts, .. answered], Problem: null);
    }

    private string RefusedTeam(string problem) => SafeText.Clean(scrubber, "aw-meta named a team this build refuses: " + problem, TitleChars);

    private static bool CanClearLegacy(HashSet<string> readTeams, int liveCount, IReadOnlyList<HomeRow> held) =>
        liveCount > 0 && readTeams.Count == liveCount && !readTeams.Contains(LegacyTeam) && HasLegacy(held);

    private static bool HasLegacy(IReadOnlyList<HomeRow> held) =>
        held.Any(static h => h.Decision is { } decision && string.Equals(HomeDecisionIdentity.MetaTeamOf(decision.Key), LegacyTeam, StringComparison.Ordinal));

    private static HomeSourceRead SourceRead(List<string> prefixes) => prefixes.Count switch
    {
        0 => new HomeSourceRead(SourceName, Ok: true) { KeyPrefixes = [] },
        1 => new HomeSourceRead(SourceName, Ok: true) { KeyPrefix = prefixes[0] },
        _ => new HomeSourceRead(SourceName, Ok: true) { KeyPrefixes = prefixes },
    };

    // The answers to the held questions of every team that was not read as live, each team read once. A team that can't be read has no answers, so its rows stay.
    private async ValueTask<List<HomeSighting>> AnsweredElsewhere(IReadOnlyList<HomeRow> held, HashSet<string> attempted, CancellationToken cancellationToken)
    {
        var answers = new List<HomeSighting>();
        var others = held
            .Select(static h => h.Decision is { } decision ? HomeDecisionIdentity.MetaTeamOf(decision.Key) : null)
            .OfType<string>()
            .Where(t => !attempted.Contains(t) && !string.Equals(t, LegacyTeam, StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal);
        foreach (var other in others)
        {
            var board = await team.ReadBoard(other, cancellationToken).ConfigureAwait(false);
            answers.AddRange(held.SelectMany(h => Answered(h, other, board.AnsweredQuestions)));
        }

        return answers;
    }

    // The held row's report when aw-meta has the answer to that very ask (team, number and time asked; legacy default rows match any live team's answer to the same ask).
    private static IEnumerable<HomeSighting> Answered(HomeRow held, string name, IReadOnlyList<MetaOwnerQuestion> answered, bool includeLegacy = false) =>
        answered
            .Where(q => MatchesAnswered(held, name, q, includeLegacy))
            .Select(q => HomeSighting.AnsweredOf(held, new HomeSurface(SourceName, Ref(q))));

    private static bool MatchesAnswered(HomeRow held, string name, MetaOwnerQuestion question, bool includeLegacy)
    {
        if (held.Decision is not { } decision || !string.Equals(decision.Facts.Version, Asked(question), StringComparison.Ordinal))
        {
            return false;
        }

        return string.Equals(decision.Key, HomeDecisionIdentity.MetaQuestion(name, question.Number), StringComparison.Ordinal)
            || (includeLegacy && string.Equals(decision.Key, HomeDecisionIdentity.MetaQuestion(LegacyTeam, question.Number), StringComparison.Ordinal));
    }

    private static string Ref(MetaOwnerQuestion question) => "q" + question.Number.ToString(CultureInfo.InvariantCulture);

    // why: whole seconds, so meta.db and the program's JSON give the same value
    private static string Asked(MetaOwnerQuestion question) => question.AskedAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

    // A health alert: a decision row the owner or the meta lane acts on. It goes away when aw-meta stops listing it (the lane is back up, the problem resolved).
    private HomeSighting AlertSighting(string name, MetaAlert alert, DateTimeOffset now)
    {
        var who = SafeText.Clean(scrubber, alert.Who, 64);
        var row = new HomeRow(
            HomeRowId.From("meta:alert:" + alert.Id),
            Version: 1,
            HomeKind.Decision,
            HomeGroup.NeedsYou,
            SafeText.Clean(scrubber, alert.Text, TitleChars),
            [new HomeFact(HomeFactKind.Why, alert.Why), new HomeFact(HomeFactKind.Ref, "alert"), new HomeFact(HomeFactKind.From, who)],
            WaitsOn: alert.Channel == HomeChannel.Minion ? "agent" : "you",
            alert.At,
            new HomeRank(Blocks: 0, AlertWeight, SinceRank: 0, Position: 0),
            BlocksList: [],
            Links: [],
            HomeState.Open,
            SnoozeUntil: null,
            DoneAt: null,
            Actions: ["open-session"],
            new HomeSource(SourceName, now, Connection: null),
            Decision: null,
            Channel: alert.Channel);
        return new HomeSighting(
            HomeDecisionIdentity.MetaAlert(name, alert.Id),
            new HomeSurface(SourceName, "alert:" + alert.Id),
            row,
            new HomeDecisionFacts(Version: alert.EventId.ToString(CultureInfo.InvariantCulture)),
            alert.Channel == HomeChannel.Minion ? HomeUrgency.Waiting : HomeUrgency.Blocking,
            alert.Channel == HomeChannel.Minion ? "The meta lane restarts it" : "Look at the session");
    }

    private HomeSighting Sighting(string name, MetaOwnerQuestion question, DateTimeOffset now)
    {
        var number = Ref(question);
        var lane = SafeText.Clean(scrubber, question.AskedBy, 64);
        var row = new HomeRow(
            HomeRowId.From("meta:question:" + number),
            Version: 1,
            HomeKind.Question,
            HomeGroup.NeedsYou,
            SafeText.Clean(scrubber, question.Text, TitleChars),
            [new HomeFact(HomeFactKind.Why, "asking"), new HomeFact(HomeFactKind.Ref, number), new HomeFact(HomeFactKind.From, lane)],
            WaitsOn: "you",
            question.AskedAt,
            new HomeRank(Blocks: 0, Weight, SinceRank: 0, Position: 0),
            BlocksList: [],
            Links: [],
            HomeState.Open,
            SnoozeUntil: null,
            DoneAt: null,
            Actions: ["answer", "open-session"],
            new HomeSource(SourceName, now, Connection: null));
        return new HomeSighting(
            HomeDecisionIdentity.MetaQuestion(name, question.Number),
            new HomeSurface(SourceName, number),
            row,
            new HomeDecisionFacts(Version: Asked(question)),
            HomeUrgency.Blocking,
            "Answer the lane's question");
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct TeamRead(string? Team, string? Prefix, IReadOnlyList<HomeSighting> Sightings, string? Problem)
    {
        internal static TeamRead Failed(string problem) => new(Team: null, Prefix: null, [], problem);
    }
}

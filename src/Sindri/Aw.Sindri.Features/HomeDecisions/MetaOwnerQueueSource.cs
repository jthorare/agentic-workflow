using System.Globalization;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>
/// The 'aw-meta-owner' source (issue 5250, issue 4918): the questions lanes asked the owner through aw-meta, read-only (the team's meta.db, or 'aw-meta owner --json --all').
/// A question Home holds is reported as answered when aw-meta has an answer for it; one aw-meta no longer lists at all is only not reported. It reads the team
/// aw-meta selected, and its keys name that team. Of every other team Home holds a question of, it reads only the answers to those questions: their other questions are not
/// reported, and when such a team can't be read its questions stay as they are. The facts version is when the question was asked. A read that does not name its team is a failed read. When aw-meta can't be read the read fails with aw-meta's reason, and the questions Home holds stay. They stay too when aw-meta is missing or has no team, which is not set up and not a failed read.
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

    public string Name => SourceName;

    public async ValueTask<HomeSourceResult> Read(IReadOnlyList<HomeRow> held, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var board = await team.ReadBoard(team: null, cancellationToken).ConfigureAwait(false);
        if (board.Outcome is MetaReadOutcome.Unavailable or MetaReadOutcome.Refused or MetaReadOutcome.NotSetUp)
        {
            var reason = SafeText.Clean(scrubber, board.Problem ?? "aw-meta could not be read", TitleChars);
            return board.Outcome == MetaReadOutcome.NotSetUp ? HomeSourceResult.NotSetUp(SourceName, reason) : HomeSourceResult.Failed(SourceName, reason);
        }

        if (string.IsNullOrEmpty(board.Team))
        {
            return HomeSourceResult.Failed(SourceName, "aw-meta did not say which team it read");
        }

        var name = board.Team;
        if (MetaQueryRules.TeamProblem(name) is { } teamProblem)
        {
            return HomeSourceResult.Failed(SourceName, SafeText.Clean(scrubber, "aw-meta named a team this build refuses: " + teamProblem, TitleChars));   // why: the name goes into every key and into the aw-meta command line
        }

        var elsewhere = await AnsweredElsewhere(held, name, cancellationToken).ConfigureAwait(false);
        // why: only a read of meta.db carries the event log; a read through the program has no events, so it says nothing about the alerts and must not clear them
        var alerts = board.Outcome == MetaReadOutcome.Database ? MetaHealthAlerts.Open([.. board.AlertEvents.Concat(board.Events).DistinctBy(static e => e.Id)]).Select(a => AlertSighting(name, a, now)) : [];
        var prefix = board.Outcome == MetaReadOutcome.Database ? HomeDecisionIdentity.MetaTeam(name) : HomeDecisionIdentity.MetaTeam(name) + "q";
        return new HomeSourceResult(
            new HomeSourceRead(SourceName, Ok: true) { KeyPrefix = prefix },
            [.. board.OwnerQuestions.Where(static q => q.Number > 0).Select(q => Sighting(name, q, now)), .. alerts, .. held.SelectMany(h => Answered(h, name, board.AnsweredQuestions)), .. elsewhere]);
    }

    // The answers to the held questions of every team but the selected one, each team read once and all side by side, since a read that hangs takes its whole
    // time limit. A team that can't be read has no answers, so its rows stay.
    private async ValueTask<IReadOnlyList<HomeSighting>> AnsweredElsewhere(IReadOnlyList<HomeRow> held, string selected, CancellationToken cancellationToken)
    {
        string[] others = [.. held
            .Select(static h => h.Decision is { } decision ? HomeDecisionIdentity.MetaTeamOf(decision.Key) : null)
            .OfType<string>()
            .Where(t => !string.Equals(t, selected, StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)];
        var boards = await Task.WhenAll(others.Select(t => team.ReadBoard(t, cancellationToken).AsTask())).ConfigureAwait(false);
        return [.. others.Zip(boards).SelectMany(read => held.SelectMany(h => Answered(h, read.First, read.Second.AnsweredQuestions)))];
    }

    // The held row's report when aw-meta has the answer to that very ask (team, number and time asked).
    private static IEnumerable<HomeSighting> Answered(HomeRow held, string name, IReadOnlyList<MetaOwnerQuestion> answered) =>
        answered
            .Where(q => string.Equals(held.Decision?.Key, HomeDecisionIdentity.MetaQuestion(name, q.Number), StringComparison.Ordinal) && string.Equals(held.Decision?.Facts.Version, Asked(q), StringComparison.Ordinal))
            .Select(q => HomeSighting.AnsweredOf(held, new HomeSurface(SourceName, Ref(q))));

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
}

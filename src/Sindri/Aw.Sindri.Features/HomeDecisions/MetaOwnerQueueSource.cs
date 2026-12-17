using System.Globalization;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>
/// The 'aw-meta-owner' source (issue 5250, issue 4918): the questions lanes asked the owner through aw-meta, read-only (the team's meta.db, or 'aw-meta owner --json').
/// A question with an answer is reported as answered. It reads the box's selected team (the legacy layout or the program's own pick), so its keys say 'default'.
/// When aw-meta can't be read the read fails with aw-meta's reason, and the questions Home holds stay.
/// </summary>
/// <param name="team">Reads aw-meta.</param>
/// <param name="scrubber">Scrubs aw-meta's text before it reaches a row.</param>
internal sealed class MetaOwnerQueueSource(IMetaTeamReader team, ITextScrubber scrubber) : IHomeDecisionSource
{
    /// <summary>The source's name.</summary>
    internal const string SourceName = "aw-meta-owner";

    /// <summary>The 'asking' reason weight (home spec §4.2 defaults).</summary>
    internal const int Weight = 6;

    /// <summary>The longest question a title carries.</summary>
    internal const int TitleChars = 160;

    public string Name => SourceName;

    public async ValueTask<HomeSourceResult> Read(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var board = await team.ReadBoard(team: null, cancellationToken).ConfigureAwait(false);
        if (board.Outcome is MetaReadOutcome.Unavailable or MetaReadOutcome.Refused)
        {
            return HomeSourceResult.Failed(SourceName, SafeText.Clean(scrubber, board.Problem ?? "aw-meta could not be read", TitleChars));
        }

        return HomeSourceResult.Good(SourceName, [.. board.OwnerQuestions.Where(static q => q.Number > 0).Select(q => Sighting(q, now))]);
    }

    private HomeSighting Sighting(MetaOwnerQuestion question, DateTimeOffset now)
    {
        var number = "q" + question.Number.ToString(CultureInfo.InvariantCulture);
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
            HomeDecisionIdentity.MetaQuestion(team: null, question.Number),
            new HomeSurface(SourceName, number),
            row,
            HomeDecisionFacts.None,
            HomeUrgency.Blocking,
            "Answer the lane's question",
            Answered: question.Answer is not null);
    }
}

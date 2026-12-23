using System.Globalization;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>
/// The 'workflow-questions' source (issue 5250): every unanswered 'ask_owner' question of a workflow run, read from the 'needs_you' view. The projection drops a
/// question's row only when it is answered, its node ended or its run ended, so a held question the whole view no longer has is reported as answered. Its facts
/// version is the ledger sequence of the ask, so the same node asking again is a new ask of the same decision. A run that works for an item gives the question the
/// item's repo, and the item's tracker key to find a board card by.
/// </summary>
/// <param name="views">The views.</param>
/// <param name="runs">The runs, for the item a question's run works for.</param>
internal sealed class WorkflowQuestionSource(IViewReader views, IWorkflowRunStore runs) : IHomeDecisionSource
{
    /// <summary>The source's name.</summary>
    internal const string SourceName = "workflow-questions";

    /// <summary>The 'question' reason weight (home spec §4.2 defaults).</summary>
    internal const int Weight = 6;

    public string Name => SourceName;

    public async ValueTask<HomeSourceResult> Read(IReadOnlyList<HomeRow> held, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var records = await views.List<NeedsYouRowRecord>(ViewNames.NeedsYou, cancellationToken).ConfigureAwait(false);
        if (records.IsError)
        {
            return HomeSourceResult.Failed(SourceName, "the needs-you view could not be read: " + records.Error.Code);
        }

        var questions = records.Value.Where(static r => r.Row.Kind == NeedsYouKind.Question).ToList();
        var sightings = new List<HomeSighting>();
        foreach (var question in questions)
        {
            if (WorkflowQuestionRef.Of(question.Row.Id.Value) is { } ask)
            {
                sightings.Add(Sighting(question, ask, await RunItem.Of(runs, views, ask.Run, cancellationToken).ConfigureAwait(false), now));
            }
        }

        var open = questions.Select(static q => q.Row.Id.Value).ToHashSet(StringComparer.Ordinal);
        sightings.AddRange(held.SelectMany(h => Closed(h, open)));
        return HomeSourceResult.Good(SourceName, sightings);
    }

    // The held row's report for each of its questions the view no longer has.
    private static IEnumerable<HomeSighting> Closed(HomeRow held, HashSet<string> open) =>
        (held.Decision?.Surfaces ?? [])
            .Where(s => string.Equals(s.Source, SourceName, StringComparison.Ordinal) && !open.Contains(s.Ref))
            .Select(s => HomeSighting.AnsweredOf(held, s));

    private static HomeSighting Sighting(NeedsYouRowRecord question, WorkflowQuestionRef ask, ItemRow? item, DateTimeOffset now) =>
        new(
            HomeDecisionIdentity.RunNode(ask.Run.Value, ask.Node.Value, ask.Item),
            new HomeSurface(SourceName, question.Row.Id.Value),
            Row(question.Row, ask, item, now),
            new HomeDecisionFacts(Version: question.Sequence.ToString(CultureInfo.InvariantCulture)),
            HomeUrgency.Blocking,
            "Answer the question",
            CardHint: item?.Alias is { } alias ? new HomeCardHint(IssueKey: alias.Value) : null);

    // The question as a Home row: the needs-you row's own title (already scrubbed), the run as its object and its workflow as who asks.
    private static HomeRow Row(NeedsYouRow asked, WorkflowQuestionRef ask, ItemRow? item, DateTimeOffset now) =>
        new(
            HomeRowId.From("sindri:" + asked.Id.Value),
            Version: 1,
            HomeKind.Question,
            HomeGroup.NeedsYou,
            asked.Title,
            [new HomeFact(HomeFactKind.Why, "question"), new HomeFact(HomeFactKind.Ref, ask.Run.Value), new HomeFact(HomeFactKind.From, "workflow " + ask.Workflow.Value)],
            WaitsOn: "you",
            asked.Since,
            new HomeRank(Blocks: 0, Weight, SinceRank: 0, Position: 0),
            BlocksList: [],
            HomeRowId.TryFrom("sindri:run:" + ask.Run.Value, out var runLink) ? [new HomeLink("run", runLink, Title: null)] : [],
            HomeState.Open,
            SnoozeUntil: null,
            DoneAt: null,
            Actions: ["answer", "open-run"],
            new HomeSource(SourceName, now, Connection: null),
            asked.Repo ?? item?.Repo);
}

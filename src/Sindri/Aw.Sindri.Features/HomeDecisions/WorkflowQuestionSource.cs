using System.Globalization;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>
/// The 'workflow-questions' source (issue 5250): every unanswered 'ask_owner' question of a workflow run, read from the 'needs_you' view. The projection drops a
/// question's row when it is answered or its run ends, so an answered question is one this source stops reporting. Its facts version is the ledger sequence of
/// the ask, so the same node asking again is a new ask of the same decision.
/// </summary>
/// <param name="views">The views.</param>
internal sealed class WorkflowQuestionSource(IViewReader views) : IHomeDecisionSource
{
    /// <summary>The source's name.</summary>
    internal const string SourceName = "workflow-questions";

    /// <summary>The 'question' reason weight (home spec §4.2 defaults).</summary>
    internal const int Weight = 6;

    private const string Prefix = "question:";

    public string Name => SourceName;

    public async ValueTask<HomeSourceResult> Read(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var records = await views.List<NeedsYouRowRecord>(ViewNames.NeedsYou, cancellationToken).ConfigureAwait(false);
        if (records.IsError)
        {
            return HomeSourceResult.Failed(SourceName, "the needs-you view could not be read: " + records.Error.Code);
        }

        return HomeSourceResult.Good(SourceName, [.. records.Value.Where(static r => r.Row.Kind == NeedsYouKind.Question).Select(r => Sighting(r, now)).OfType<HomeSighting>()]);
    }

    // 'question:<slug>@<revision>:<occurrence>:<node>' and ':<item>' inside a loop; a row id of another shape makes no sighting.
    private static HomeSighting? Sighting(NeedsYouRowRecord record, DateTimeOffset now)
    {
        var id = record.Row.Id.Value;
        var parts = id.StartsWith(Prefix, StringComparison.Ordinal) ? id[Prefix.Length..].Split(':') : [];
        var at = parts.Length is 3 or 4 ? parts[0].IndexOf('@', StringComparison.Ordinal) : -1;
        int? item = null;
        if (parts.Length == 4)
        {
            item = int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var position) ? position : -1;
        }

        if (at <= 0 || item < 0)
        {
            return null;
        }

        var run = $"{parts[0]}:{parts[1]}";
        return new HomeSighting(
            HomeDecisionIdentity.RunNode(run, parts[2], item),
            new HomeSurface(SourceName, id),
            Row(record.Row, run, parts[0][..at], now),
            new HomeDecisionFacts(Version: record.Sequence.ToString(CultureInfo.InvariantCulture)),
            HomeUrgency.Blocking,
            "Answer the question");
    }

    // The question as a Home row: the needs-you row's own title (already scrubbed), the run as its object and its workflow as who asks.
    private static HomeRow Row(NeedsYouRow asked, string run, string workflow, DateTimeOffset now) =>
        new(
            HomeRowId.From("sindri:" + asked.Id.Value),
            Version: 1,
            HomeKind.Question,
            HomeGroup.NeedsYou,
            asked.Title,
            [new HomeFact(HomeFactKind.Why, "question"), new HomeFact(HomeFactKind.Ref, run), new HomeFact(HomeFactKind.From, "workflow " + workflow)],
            WaitsOn: "you",
            asked.Since,
            new HomeRank(Blocks: 0, Weight, SinceRank: 0, Position: 0),
            BlocksList: [],
            HomeRowId.TryFrom("sindri:run:" + run, out var runLink) ? [new HomeLink("run", runLink, Title: null)] : [],
            HomeState.Open,
            SnoozeUntil: null,
            DoneAt: null,
            Actions: ["answer", "open-run"],
            new HomeSource(SourceName, now, Connection: null),
            asked.Repo);
}

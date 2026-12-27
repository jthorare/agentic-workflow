using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Core.CardTies;

/// <summary>The board card of an agent launch a person asks for. It names the card only; it does not decide whether an agent may start.</summary>
/// <param name="launches">The card an earlier launch's request named.</param>
/// <param name="runs">The run of a step's agent.</param>
/// <param name="views">The cards, the runs and the work items.</param>
public sealed class LaunchCards(IGraphLaunchRuns launches, IWorkflowRunStore runs, IViewReader views)
{
    /// <summary>The work item a card's first agent opens in <paramref name="repo"/> when the card has none yet.</summary>
    /// <param name="card">The card.</param>
    /// <param name="repo">The repo.</param>
    /// <returns>The work item's id.</returns>
    public static ItemId WorkItemOf(BoardCardId card, RepoName repo) =>
        ItemId.From("ITM-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"wake-item|{card.Value}|{repo.Value}")))[..32]);

    /// <summary>The card of an earlier launch: the one its request named, else the card of the run whose step it was.</summary>
    /// <param name="launch">The earlier launch.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The card, or null for the launch of no card.</returns>
    public async ValueTask<Result<BoardCardId?>> OfLaunch(LaunchRow launch, CancellationToken cancellationToken)
    {
        var named = await launches.CardOf(launch.Id, cancellationToken).ConfigureAwait(false);
        if (named.IsError || named.Value is not null || !WorkflowRunId.TryFrom(launch.Step.Run ?? string.Empty, out var id))
        {
            return named;
        }

        var run = await runs.Get(id, cancellationToken).ConfigureAwait(false);
        return run.Map(static found => CardBoundRun.CardOf(found.Trigger));
    }

    /// <summary>The card that holds a work item, when exactly one card on the boards does: by its Linear issue, by one of its runs or by the work item of its first agent.</summary>
    /// <param name="item">The work item.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The card; null when no card or several cards hold the item.</returns>
    public async ValueTask<Result<BoardCardId?>> Holding(ItemRow item, CancellationToken cancellationToken)
    {
        var cards = await views.List<BoardCardRow>(ViewNames.BoardCards, cancellationToken).ConfigureAwait(false);
        var listed = await views.List<WorkflowRunRow>(ViewNames.WorkflowRuns, cancellationToken).ConfigureAwait(false);
        if (cards.IsError || listed.IsError)
        {
            return cards.IsError ? cards.Error : listed.Error;
        }

        var ran = listed.Value.Where(r => r.ItemId == item.Id && !string.Equals(r.Mode, WorkflowRunMode.Test, StringComparison.Ordinal))
            .Select(static r => CardBoundRun.CardOf(r.Trigger)).OfType<BoardCardId>().ToHashSet();
        var holding = cards.Value.Where(c => !c.Archived && (ran.Contains(c.Id) || Names(c, item))).Take(2).ToList();
        return Results.Success<BoardCardId?>(holding.Count == 1 ? holding[0].Id : null);
    }

    private static bool Names(BoardCardRow card, ItemRow item) =>
        (item.Repo is { } repo && WorkItemOf(card.Id, repo) == item.Id)
        || (card.Source is { } source && string.Equals(source.Kind, BoardCardSource.Linear, StringComparison.Ordinal) && string.Equals(item.Link?.Value, "linear:issue/" + source.Identity, StringComparison.Ordinal));
}

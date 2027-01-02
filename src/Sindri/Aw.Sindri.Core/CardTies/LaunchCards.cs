using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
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
    /// <returns>The card, known when the launch or its run already has it from Sindri.</returns>
    public async ValueTask<Result<LaunchCard>> OfLaunch(LaunchRow launch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(launch);
        var named = await launches.CardOf(launch.Id, cancellationToken).ConfigureAwait(false);
        var stamped = await launches.StampedCardOf(launch.Id, cancellationToken).ConfigureAwait(false);
        if (named.IsError || stamped.IsError)
        {
            return named.IsError ? named.Error : stamped.Error;
        }

        if (named.Value is { } asked && stamped.Value == asked)
        {
            return new LaunchCard(asked, Known: true);
        }

        return WorkflowRunId.TryFrom(launch.Step.Run ?? string.Empty, out var id)
            ? await OfRun(id, named.Value, cancellationToken).ConfigureAwait(false)
            : new LaunchCard(named.Value, Known: false);
    }

    // why: a step's agent names no card of its own unless it was resumed; its run says which card it counts for and whose files are its
    private async ValueTask<Result<LaunchCard>> OfRun(WorkflowRunId id, BoardCardId? named, CancellationToken cancellationToken)
    {
        var run = await runs.Get(id, cancellationToken).ConfigureAwait(false);
        if (run.IsError)
        {
            return run.Error;
        }

        var card = named ?? CardBoundRun.CardOf(run.Value.Trigger);
        return new LaunchCard(card, Known: card is not null && CardBoundRun.StampedCardOf(run.Value.Trigger) == card);
    }

    /// <summary>The card that holds a work item, when exactly one card on the boards does: by its Linear issue, by one of its runs or by the work item of its first agent.</summary>
    /// <param name="item">The work item.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>
    /// The card; none when no card or several cards hold the item. It is known only by what Sindri wrote itself: the work item of the card's first agent, or a stamped run on it.
    /// An issue key on a card is a caller's to write.
    /// </returns>
    public async ValueTask<Result<LaunchCard>> Holding(ItemRow item, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        var cards = await views.List<BoardCardRow>(ViewNames.BoardCards, cancellationToken).ConfigureAwait(false);
        var listed = await views.List<WorkflowRunRow>(ViewNames.WorkflowRuns, cancellationToken).ConfigureAwait(false);
        if (cards.IsError || listed.IsError)
        {
            return cards.IsError ? cards.Error : listed.Error;
        }

        var ran = listed.Value.Where(r => r.ItemId == item.Id && !string.Equals(r.Mode, WorkflowRunMode.Test, StringComparison.Ordinal)).ToList();
        var counted = ran.Select(static r => CardBoundRun.CardOf(r.Trigger)).OfType<BoardCardId>().ToHashSet();
        var holding = cards.Value.Where(c => !c.Archived && (counted.Contains(c.Id) || Names(c, item))).Take(2).ToList();
        if (holding.Count != 1)
        {
            return new LaunchCard(Card: null, Known: false);
        }

        var card = holding[0].Id;
        return new LaunchCard(card, Known: OwnItem(card, item) || ran.Exists(r => CardBoundRun.StampedCardOf(r.Trigger) == card));
    }

    private static bool OwnItem(BoardCardId card, ItemRow item) => item.Repo is { } repo && WorkItemOf(card, repo) == item.Id;

    private static bool Names(BoardCardRow card, ItemRow item) =>
        OwnItem(card.Id, item)
        || (card.Source is { } source && string.Equals(source.Kind, BoardCardSource.Linear, StringComparison.Ordinal) && string.Equals(item.Link?.Value, "linear:issue/" + source.Identity, StringComparison.Ordinal));
}

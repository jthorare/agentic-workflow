using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Context.Core.Trust;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Items;
using Aw.Sindri.Core.Items.Vocabulary;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.OpenItem;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Starts the first agent of a card (issue 6086), under the card's lock: an attended open of a work item, so it works in a worktree of its own, with the card's text as its first message.
/// The launch's id and the item's id come from the card, so a second press finds the first one and starts nothing.
/// </summary>
internal sealed class CardFirstAgent(
    IViewReader views, ILedgerStore ledger, EventFactory events, HeldLease held, OpenRequests opening, IBoardCards cards, ICardWakes wakes, OpenTarget target, BoardRepos repos, TimeProvider clock)
{
    /// <summary>What became of the message; null when the card is not one that never had an agent.</summary>
    internal async ValueTask<Result<CardAgentTold?>> Tell(BoardCardDetail card, NewCardWake message, Func<string, string> scrub, CancellationToken cancellationToken)
    {
        var found = await Look(card, cancellationToken).ConfigureAwait(false);
        if (found.IsError || found.Value is not { } first)
        {
            return found.IsError ? found.Error : Results.Success<CardAgentTold?>(value: null);
        }

        return first.Asked
            ? await Beside(card, message, first.Launch, cancellationToken).ConfigureAwait(false)
            : await Start(card, message with { Launch = first.Launch.Value }, scrub, first, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Whether the card never had an agent and none starts: an agent session may start one then, on a card that is not its own.</summary>
    internal async ValueTask<Result<bool>> Never(BoardCardDetail card, CancellationToken cancellationToken)
    {
        var found = await Look(card, cancellationToken).ConfigureAwait(false);
        return found.IsError ? found.Error : found.Value is { Asked: false };
    }

    // why: a card with an open run, a link to any other session or an agent of its own that started and ended has had an agent, or gets one by itself
    private async ValueTask<Result<FirstStart?>> Look(BoardCardDetail card, CancellationToken cancellationToken)
    {
        var none = Results.Success<FirstStart?>(value: null);
        var runs = await CardRunIndex.Fresh(views, cancellationToken).ConfigureAwait(false);
        if (runs.IsError || runs.Value.Of(card.Card.Id.Value).Any(static r => CardReplyTargets.IsOpen(r.Status)))
        {
            return runs.IsError ? runs.Error : none;
        }

        var tried = new List<ItemId>();
        for (var attempt = 0; ; attempt++)
        {
            var launch = Id(card.Card.Id, attempt);
            var asked = await ledger.ByKey(Key(launch), cancellationToken).ConfigureAwait(false);
            if (asked.IsError)
            {
                return asked.Error;
            }

            var row = asked.Value is null ? Results.Success<LaunchRow?>(value: null) : await views.Get<LaunchRow>(ViewNames.Launches, launch.Value, cancellationToken).ConfigureAwait(false);
            if (row.IsError)
            {
                return row.Error;
            }

            if (row.Value?.State == LaunchState.Failed)
            {
                var payload = events.Payload<ItemOpenRequested>(asked.Value!);
                if (payload.IsError)
                {
                    return payload.Error;
                }

                tried.Add(payload.Value.Item);
                continue;
            }

            var ours = Enumerable.Range(0, attempt + 1).Select(i => LaunchSessionName.For(Id(card.Card.Id, i))).ToHashSet(StringComparer.Ordinal);
            return !CardSessionLinks.Of(card).IsSubsetOf(ours) || row.Value is { State: LaunchState.Started, Live: false }
                ? none
                : new FirstStart(launch, asked.Value is not null, tried);
        }
    }

    /// <summary>Whether this message is the one that started a card's agent, as its first message.</summary>
    internal async ValueTask<Result<bool>> Opened(CardWake wake, CancellationToken cancellationToken)
    {
        if (wake.Launch is not { } launch)
        {
            return false;
        }

        var asked = await ledger.ByKey($"{EventTypes.ItemOpenRequested}:{launch}", cancellationToken).ConfigureAwait(false);
        if (asked.IsError || asked.Value is null)
        {
            return asked.IsError ? asked.Error : false;
        }

        var payload = events.Payload<ItemOpenRequested>(asked.Value);
        return payload.IsError ? payload.Error : string.Equals(payload.Value.Say, wake.Payload, StringComparison.Ordinal);
    }

    /// <summary>The answer for an agent that starts or runs when there is nothing to tell it.</summary>
    internal static CardAgentTold Same(NewCardWake message, string launch) =>
        new(new CardWake(message.Card, message.Request, message.Hash, string.Empty, CardWakeState.Delivered) { Launch = launch }, launch, Run: null, Node: null, Note: null) { Started = true };

    private async ValueTask<Result<CardAgentTold?>> Beside(BoardCardDetail card, NewCardWake message, LaunchId launch, CancellationToken cancellationToken)
    {
        if (message.Payload.Length == 0)
        {
            return Same(message, launch.Value);
        }

        var linked = await Link(card.Card.Id, launch, cancellationToken).ConfigureAwait(false);
        var kept = linked.IsError ? linked.Error : await wakes.Add(message with { Launch = launch.Value }, cancellationToken).ConfigureAwait(false);
        return kept.IsError ? kept.Error : new CardAgentTold(kept.Value.Wake, launch.Value, Run: null, Node: null, CardWakeSentences.Waiting);
    }

    // why: what can refuse is asked before anything is written, and the message is kept before the session, so no session starts for a message the queue refuses
    private async ValueTask<Result<CardAgentTold?>> Start(BoardCardDetail card, NewCardWake message, Func<string, string> scrub, FirstStart first, CancellationToken cancellationToken)
    {
        var launch = first.Launch;
        var work = await Work(card, first.Tried, cancellationToken).ConfigureAwait(false);
        if (work.IsError)
        {
            return work.Error;
        }

        var repo = await Repo(card, work.Value, message.Repo, cancellationToken).ConfigureAwait(false);
        if (repo.IsError)
        {
            return repo.Error;
        }

        var existing = work.Value.FirstOrDefault(i => i.Repo == repo.Value);
        var item = existing?.Id ?? ItemIdOf(card.Card.Id, repo.Value);
        var busy = await Busy(item, cancellationToken).ConfigureAwait(false);
        if (busy.IsError)
        {
            return busy.Error;
        }

        var chosen = await target.Decide(new OpenItemRequest(ItemRef.To(item), LaunchMode.Open, Target: null, ItemVersion: 0), repo.Value, session: null, cancellationToken).ConfigureAwait(false);
        if (chosen.IsError)
        {
            return chosen.Error;
        }

        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var say = scrub(CardOpening.Of(card.Card, message.Payload, CardWakeSentences.IsPerson(message.Source)));
        var kept = await wakes.Add(message with { Payload = say }, cancellationToken).ConfigureAwait(false);
        if (kept.IsError)
        {
            return kept.Error;
        }

        var linked = await Link(card.Card.Id, launch, cancellationToken).ConfigureAwait(false);
        if (linked.IsError)
        {
            return linked.Error;
        }

        using var turn = await opening.Turn(cancellationToken).ConfigureAwait(false);
        var created = new ItemCreated(CommandId.From(Guid.Parse(message.Request)), item, scrub(UntrustedFence.Cap(card.Card.Title)), repo.Value, Link: null, Body: null, Owner: null);
        var made = existing is null
            ? await ledger.Append(events.Entry(EventTypes.ItemCreated, created, $"{EventTypes.ItemCreated}:{item.Value}", item.Value), grant, cancellationToken).ConfigureAwait(false)
            : null;
        var requested = new ItemOpenRequested(launch, item, LaunchMode.Open, chosen.Value.Target, chosen.Value.ChosenBy) { Say = say };
        var appended = made is { IsError: true } failed ? failed : await ledger.Append(events.Entry(EventTypes.ItemOpenRequested, requested, Key(launch), item.Value), grant, cancellationToken).ConfigureAwait(false);
        if (appended.IsError)
        {
            return appended.Error;
        }

        opening.Note(item, launch);

        // why: the message is the session's first one, so it is never typed into it again
        var taken = await wakes.Next(card.Card.Id, message.Request, CancellationToken.None).ConfigureAwait(false);
        if (taken.IsSuccess && taken.Value is not null)
        {
            _ = await wakes.Settle(message.Request, proven: true, CancellationToken.None).ConfigureAwait(false);
        }

        return taken.IsError ? taken.Error : new CardAgentTold(kept.Value.Wake with { State = CardWakeState.Delivered }, launch.Value, Run: null, Node: null, Note: null) { Started = true };
    }

    private async ValueTask<Result<Unit>> Link(BoardCardId card, LaunchId launch, CancellationToken cancellationToken)
    {
        var linked = await cards.Link(new BoardCardLinking(card, BoardCardLinkKind.Session, "claude-code/" + LaunchSessionName.For(launch)), cancellationToken).ConfigureAwait(false);
        return linked.IsError ? linked.Error : Unit.Value;
    }

    // the card's open work items: of an earlier try, of its Linear issue and of its runs
    private async ValueTask<Result<IReadOnlyList<ItemRow>>> Work(BoardCardDetail card, IReadOnlyList<ItemId> tried, CancellationToken cancellationToken)
    {
        var items = await views.List<ItemRow>(ViewNames.Items, cancellationToken).ConfigureAwait(false);
        var runs = await CardRunIndex.Fresh(views, cancellationToken).ConfigureAwait(false);
        if (items.IsError || runs.IsError)
        {
            return items.IsError ? items.Error : runs.Error;
        }

        var named = tried.Concat(runs.Value.Of(card.Card.Id.Value).Select(static r => r.ItemId).OfType<ItemId>()).ToHashSet();
        var issue = card.Card.Source is { Kind: BoardCardSource.Linear } source ? "linear:issue/" + source.Identity : null;
        return Results.Success<IReadOnlyList<ItemRow>>([.. items.Value.Where(i => !ItemStates.IsClosed(i.State) && (named.Contains(i.Id) || (issue is not null && string.Equals(i.Link?.Value, issue, StringComparison.Ordinal))))]);
    }

    // why: a session on the card's work item that the card does not link is an agent of the card all the same
    private async ValueTask<Result<Unit>> Busy(ItemId item, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var ofItem = listed.Value.Where(l => l.Item == item).ToList();
        return ofItem.Exists(l => l.Live || LaunchRules.InFlight(l, clock.GetUtcNow())) || opening.Unseen(item, ofItem) is not null
            ? SindriErrors.LaunchInProgress.With($"A session starts or works on {item.Value}, the card's work item, so no second agent starts beside it; nothing was sent (fix: write in that session)")
            : Unit.Value;
    }

    // the repo of the card's pull request, issue or branch; else the board's; else the one kept on the card's work item; else the one the caller named
    private async ValueTask<Result<RepoName>> Repo(BoardCardDetail card, IReadOnlyList<ItemRow> work, string? named, CancellationToken cancellationToken)
    {
        var board = await views.Get<BoardRow>(ViewNames.Boards, card.Card.Board.Value, cancellationToken).ConfigureAwait(false);
        var read = board.IsError ? board.Error : await repos.Read(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var wanted = OfCard(card) ?? board.Value?.Repo ?? work.Select(static i => i.Repo?.Value).FirstOrDefault(static r => r is not null) ?? named;
        foreach (var (checkout, slug) in read.Value)
        {
            if (wanted is not null && (string.Equals(slug, wanted, StringComparison.OrdinalIgnoreCase) || string.Equals(checkout.Name, wanted, StringComparison.Ordinal)))
            {
                return RepoName.From(checkout.Name);
            }
        }

        return SindriErrors.WakeNoRepo.With(wanted is null
            ? $"Card {card.Card.Id.Value} names no repo and neither does its board; nothing was started (fix: send the same call with 'repo')"
            : $"{wanted} is no repo of this computer; nothing was started (fix: sindri repo add <path>)");
    }

    private static string? OfCard(BoardCardDetail card)
    {
        var branch = card.Links.FirstOrDefault(static l => string.Equals(l.Kind, nameof(BoardCardLinkKind.Branch), StringComparison.OrdinalIgnoreCase))?.Reference;
        return BoardPr.TryParse(card.Card.PrimaryPr, out var repo, out _) || BoardPr.TryParse(card.Card.IssueKey, out repo, out _)
            ? repo
            : branch?.Split(':', 2)[0];
    }

    private sealed record FirstStart(LaunchId Launch, bool Asked, IReadOnlyList<ItemId> Tried);

    private static string Key(LaunchId launch) => $"{EventTypes.ItemOpenRequested}:{launch.Value}";

    private static LaunchId Id(BoardCardId card, int attempt) =>
        LaunchId.From("LCH-" + Hex(string.Create(CultureInfo.InvariantCulture, $"wake-first|{card.Value}|{attempt}")));

    private static ItemId ItemIdOf(BoardCardId card, RepoName repo) => ItemId.From("ITM-" + Hex($"wake-item|{card.Value}|{repo.Value}"));

    private static string Hex(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..32];
}

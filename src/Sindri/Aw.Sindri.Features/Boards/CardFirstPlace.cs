using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardTies;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Items;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Where a card's first agent works (issue 6086): its repo and its work item, with no session beside it.</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardFirstPlace(IViewReader views, BoardRepos repos, OpenRequests opening, TimeProvider clock)
{
    /// <summary>The repo and the work item, or why no agent can start.</summary>
    /// <param name="card">The card.</param>
    /// <param name="tried">The work items of earlier tries.</param>
    /// <param name="named">The repo the caller named, or null.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    internal async ValueTask<Result<FirstPlace>> Find(BoardCardDetail card, IReadOnlyList<ItemId> tried, string? named, CancellationToken cancellationToken)
    {
        var work = await Work(card, tried, cancellationToken).ConfigureAwait(false);
        if (work.IsError)
        {
            return work.Error;
        }

        var repo = await Repo(card, work.Value, named, cancellationToken).ConfigureAwait(false);
        if (repo.IsError)
        {
            return repo.Error;
        }

        var existing = work.Value.FirstOrDefault(i => i.Repo == repo.Value);
        var item = existing?.Id ?? LaunchCards.WorkItemOf(card.Card.Id, repo.Value);
        var busy = await Busy(item, cancellationToken).ConfigureAwait(false);
        return busy.IsError ? busy.Error : new FirstPlace(item, repo.Value, existing is not null);
    }

    /// <summary>The work item of an agent that is switched (issue 5696): the new one goes on with it, and nobody else may work there.</summary>
    internal async ValueTask<Result<FirstPlace>> After(BoardCardDetail card, LaunchRow old, CancellationToken cancellationToken)
    {
        var repo = old.Repo is { } known ? known : await RepoOf(card, cancellationToken).ConfigureAwait(false);
        var busy = repo.IsError ? repo.Error : await Busy(old.Item, cancellationToken, old.Id).ConfigureAwait(false);
        return busy.IsError ? busy.Error : new FirstPlace(old.Item, repo.Value, Exists: true);
    }

    /// <summary>The repo alone, with no look at who works there.</summary>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    internal async ValueTask<Result<RepoName>> RepoOf(BoardCardDetail card, CancellationToken cancellationToken)
    {
        var work = await Work(card, [], cancellationToken).ConfigureAwait(false);
        return work.IsError ? work.Error : await Repo(card, work.Value, named: null, cancellationToken).ConfigureAwait(false);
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
        var issue = card.Card.Source is { } source && string.Equals(source.Kind, BoardCardSource.Linear, StringComparison.Ordinal) ? "linear:issue/" + source.Identity : null;
        return Results.Success<IReadOnlyList<ItemRow>>([.. items.Value.Where(i => !ItemStates.IsClosed(i.State) && (named.Contains(i.Id) || (issue is not null && string.Equals(i.Link?.Value, issue, StringComparison.Ordinal))))]);
    }

    // why: a session on the card's work item that the card does not link is an agent of the card all the same
    private async ValueTask<Result<Unit>> Busy(ItemId item, CancellationToken cancellationToken, LaunchId? past = null)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var ofItem = listed.Value.Where(l => l.Item == item).ToList();
        return ofItem.Exists(l => l.Id != past && (l.Live || LaunchRules.InFlight(l, clock.GetUtcNow()))) || opening.Unseen(item, ofItem) is not null
            ? SindriErrors.LaunchInProgress.With($"A session starts or works on {item.Value}, the card's work item, so no second agent starts beside it; nothing was sent (fix: write in that session)")
            : Unit.Value;
    }

    // the repo of the card's pull request, issue or branch; else the board's; else the one kept on the card's work item; else, also when that one is not here, the one the caller named
    private async ValueTask<Result<RepoName>> Repo(BoardCardDetail card, IReadOnlyList<ItemRow> work, string? named, CancellationToken cancellationToken)
    {
        var board = await views.Get<BoardRow>(ViewNames.Boards, card.Card.Board.Value, cancellationToken).ConfigureAwait(false);
        var read = board.IsError ? board.Error : await repos.Read(cancellationToken, forRead: false).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var wanted = OfCard(card) ?? board.Value?.Repo ?? work.Select(static i => i.Repo?.Value).FirstOrDefault(static r => r is not null) ?? named;
        // why: the rail offers a choice after SND-WAKE-017, so a choice must work when the card's own repo is not on this computer
        var found = Checkout(read.Value, wanted) ?? Checkout(read.Value, named);
        return found is null ? NoRepo(card, wanted) : RepoName.From(found);
    }

    private static string? Checkout(IReadOnlyList<(RepoEntry Checkout, string? Repo)> repos, string? wanted) =>
        repos.Where(r => wanted is not null && Is(r.Checkout.Name, r.Repo, wanted)).Select(static r => r.Checkout.Name).FirstOrDefault();

    private static bool Is(string name, string? slug, string wanted) => string.Equals(slug, wanted, StringComparison.OrdinalIgnoreCase) || string.Equals(name, wanted, StringComparison.Ordinal);

    private static Error NoRepo(BoardCardDetail card, string? wanted) => SindriErrors.WakeNoRepo.With(wanted is null
        ? $"Card {card.Card.Id.Value} names no repo and neither does its board; nothing was started (fix: send the same call with 'repo')"
        : $"{wanted} is no repo of this computer; nothing was started (fix: sindri repo add <path>)");

    private static string? OfCard(BoardCardDetail card)
    {
        var branch = card.Links.FirstOrDefault(static l => string.Equals(l.Kind, nameof(BoardCardLinkKind.Branch), StringComparison.OrdinalIgnoreCase))?.Reference;
        return BoardPr.TryParse(card.Card.PrimaryPr, out var repo, out _) || BoardPr.TryParse(card.Card.IssueKey, out repo, out _)
            ? repo
            : branch?.Split(':', 2)[0];
    }
}

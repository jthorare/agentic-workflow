using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>Finds the worktree a card's newest agent works in, by the same session links the card's branches are read from.</summary>
/// <param name="views">The card's history.</param>
/// <param name="launches">The agents Sindri started.</param>
/// <param name="repos">The profile's checkouts.</param>
internal sealed class CardWorkplaces(IBoardViewReader views, ILaunchViews launches, BoardRepos repos)
{
    /// <summary>The card's workplace.</summary>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The workplace; null when no agent of the card has a worktree of its own; or the error of a read.</returns>
    internal async ValueTask<Result<CardWorkplace?>> Of(BoardCardId card, CancellationToken cancellationToken)
    {
        var history = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Value, cancellationToken).ConfigureAwait(false);
        if (history.IsError)
        {
            return history.Error;
        }

        var sessions = history.Value.Where(CardSessionLinks.IsLink).Select(static l => CardSessionLinks.Id(BoardCardTarget.Reference(l.Target!)))   // why: a link names its target
            .ToHashSet(StringComparer.Ordinal);
        if (sessions.Count == 0)
        {
            return Results.Success<CardWorkplace?>(value: null);
        }

        var started = await launches.Since(DateTimeOffset.MinValue, cancellationToken).ConfigureAwait(false);
        if (started.IsError)
        {
            return started.Error;
        }

        var checkouts = await repos.Read(cancellationToken).ConfigureAwait(false);
        if (checkouts.IsError)
        {
            return checkouts.Error;
        }

        var paths = checkouts.Value.ToDictionary(static c => c.Checkout.Name, static c => c.Checkout.Path.TrimEnd('/'), StringComparer.Ordinal);
        return Results.Success(CardSessionLinks.Follow(started.Value, sessions).OrderByDescending(static l => l.RequestedAt).Select(l => Place(l, paths)).FirstOrDefault(static p => p is not null));
    }

    // why never the main checkout: its commit says nothing about this card
    private static CardWorkplace? Place(LaunchRow launch, Dictionary<string, string> paths) =>
        launch is { Folder: { } folder, Repo: { } repo } && paths.TryGetValue(repo.Value, out var path) && !string.Equals(path, folder.TrimEnd('/'), StringComparison.Ordinal)
            ? new CardWorkplace(path, folder)
            : null;
}

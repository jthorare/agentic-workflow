using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>
/// Finds the worktree a card's work is in, for Try it and for the proof alike: the worktree of the newest agent Sindri started for the card, else a tracked worktree of the card or its pull request,
/// else the folder of a live agent session the card links.
/// </summary>
/// <param name="views">The card's history and the tracked worktrees.</param>
/// <param name="launches">The agents Sindri started.</param>
/// <param name="repos">The profile's checkouts.</param>
/// <param name="running">The live agent sessions.</param>
internal sealed class CardWorkplaces(IViewReader views, ILaunchViews launches, BoardRepos repos, ISessionSnapshot running)
{
    /// <summary>The card's workplace.</summary>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The workplace; null when the card has no worktree of its own; or the error of a read.</returns>
    internal ValueTask<Result<CardWorkplace?>> Of(BoardCardRow card, CancellationToken cancellationToken) => Of(card.Id, card.PrimaryPr, [], cancellationToken);

    /// <summary>The workplace of what a board shows: a stored card, an open pull request without one, or a live session.</summary>
    /// <param name="card">The stored card, or null.</param>
    /// <param name="pr">The pull request, or null.</param>
    /// <param name="linked">Session refs or ids besides the ones the card's history links.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The workplace; null when there is no worktree of its own; or the error of a read.</returns>
    internal async ValueTask<Result<CardWorkplace?>> Of(BoardCardId? card, string? pr, IReadOnlyList<string> linked, CancellationToken cancellationToken)
    {
        var sessions = linked.Select(CardSessionLinks.Id).ToHashSet(StringComparer.Ordinal);
        if (card is { } stored)
        {
            var history = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, stored.Value, cancellationToken).ConfigureAwait(false);
            if (history.IsError)
            {
                return history.Error;
            }

            sessions.UnionWith(history.Value.Where(CardSessionLinks.IsLink).Select(static l => CardSessionLinks.Id(BoardCardTarget.Reference(l.Target!))));   // why: a link names its target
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
        var launched = CardSessionLinks.Follow(started.Value, sessions).OrderByDescending(static l => l.RequestedAt)
            .Select(l => Place(l.Repo?.Value, l.Folder, paths)).FirstOrDefault(static p => p is not null);
        if (launched is not null)
        {
            return Results.Success<CardWorkplace?>(launched);
        }

        var tracked = await views.List<WorktreeRow>(ViewNames.Worktrees, cancellationToken).ConfigureAwait(false);
        return tracked.IsError
            ? tracked.Error
            : Results.Success(Tracked(card, pr, tracked.Value, paths) ?? Live(sessions, paths));
    }

    private static CardWorkplace? Tracked(BoardCardId? card, string? pr, IReadOnlyList<WorktreeRow> rows, Dictionary<string, string> paths) =>
        rows.Where(w => (card is not null && w.Card == card) || (pr is not null && string.Equals(w.PrimaryPr, pr, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(static w => w.CreatedAt).Select(w => Place(w.Repo, w.Path, paths)).FirstOrDefault(static p => p is not null);

    // an agent Sindri didn't start: only the folder it works in says where, and only a folder under a checkout says which repo
    private CardWorkplace? Live(HashSet<string> sessions, Dictionary<string, string> paths) =>
        (running.Current?.Sessions ?? []).Where(s => sessions.Contains(s.Ref.Id.Value)).OrderByDescending(static s => s.StartedAt ?? DateTimeOffset.MinValue)
            .Select(s => Place(paths.FirstOrDefault(p => s.Cwd?.StartsWith(p.Value + "/", StringComparison.Ordinal) == true).Key, s.Cwd, paths))
            .FirstOrDefault(static p => p is not null);

    // why never the main checkout: its commit says nothing about this card
    private static CardWorkplace? Place(string? repo, string? folder, Dictionary<string, string> paths) =>
        repo is not null && folder is not null && paths.TryGetValue(repo, out var path) && !string.Equals(path, folder.TrimEnd('/'), StringComparison.Ordinal)
            ? new CardWorkplace(path, folder, repo)
            : null;
}

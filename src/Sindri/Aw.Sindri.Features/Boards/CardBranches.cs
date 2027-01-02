using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The branches a card's work is on (issue 6750): the ones linked to the card, and the ones of the agents it links that Sindri started in a worktree of their own, by hand or for the card. Such an
/// agent is on the branch its worktree was made on, or on the one it switched to. A card with any of these, or a run, also has the branch 'open_draft_pr' publishes it on.
/// </summary>
/// <param name="views">The card's history.</param>
/// <param name="launches">The agents Sindri started.</param>
/// <param name="repos">The 'owner/name' of each profile repo.</param>
/// <param name="tips">The branch a worktree is on.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardBranches(IBoardViewReader views, ILaunchViews launches, BoardRepos repos, IBranchTips tips)
{
    /// <summary>The start of the folder name of every worktree made for an open.</summary>
    internal const string Opened = "sindri-open-";

    /// <summary>Names the card's branches.</summary>
    /// <param name="card">The card.</param>
    /// <param name="boardRepo">The board's 'owner/name', or null when it names none.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The branches, each once; or the error of a read.</returns>
    internal async ValueTask<Result<IReadOnlyList<CardBranch>>> Of(BoardCardRow card, string? boardRepo, CancellationToken cancellationToken)
    {
        var history = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Id.Value, cancellationToken).ConfigureAwait(false);
        if (history.IsError)
        {
            return history.Error;
        }

        var branches = history.Value.Select(Linked).OfType<CardBranch>().ToList();
        var sessions = history.Value.Where(CardSessionLinks.IsLink).Select(static l => l.Target).OfType<string>().Select(static t => CardSessionLinks.Id(BoardCardTarget.Reference(t))).ToHashSet(StringComparer.Ordinal);
        if (sessions.Count > 0)
        {
            var seated = await Seated(sessions, cancellationToken).ConfigureAwait(false);
            if (seated.IsError)
            {
                return seated.Error;
            }

            branches.AddRange(seated.Value);
        }

        // why only with a sign of work: every other card would cost a forge call on every tick
        if (branches.Count > 0 || history.Value.Any(IsRun))
        {
            foreach (var repo in boardRepo is null ? branches.Select(static b => b.Repo).Distinct(StringComparer.OrdinalIgnoreCase).ToList() : [boardRepo])
            {
                branches.Add(new CardBranch(repo, OpenDraftPrBlock.BranchOf(card.Id)));
            }
        }

        return Results.Success<IReadOnlyList<CardBranch>>([.. branches.Distinct()]);
    }

    private static bool IsRun(BoardCardHistoryRow line) =>
        line is { Change: BoardCardChange.Linked, Target: { } target } && string.Equals(BoardCardTarget.Kind(target), "run", StringComparison.Ordinal);

    // 'branch:owner/name:the/branch'
    private static CardBranch? Linked(BoardCardHistoryRow line) =>
        line is { Change: BoardCardChange.Linked, Target: { } target } && string.Equals(BoardCardTarget.Kind(target), "branch", StringComparison.Ordinal)
            && BoardCardTarget.Reference(target).Split(':', 2) is [{ Length: > 0 } repo, { Length: > 0 } branch]
                ? new CardBranch(repo, branch)
                : null;

    private async ValueTask<Result<List<CardBranch>>> Seated(HashSet<string> sessions, CancellationToken cancellationToken)
    {
        var started = await launches.Since(DateTimeOffset.MinValue, cancellationToken).ConfigureAwait(false);
        var profile = started.IsError ? started.Error : await repos.Read(cancellationToken).ConfigureAwait(false);
        if (profile.IsError)
        {
            return profile.Error;
        }

        var branches = new List<CardBranch>();
        foreach (var launch in started.Value.Where(l => CardSessionLinks.Names(l, sessions)))
        {
            var repo = profile.Value.FirstOrDefault(r => string.Equals(r.Checkout.Name, launch.Repo?.Value, StringComparison.Ordinal)).Repo;
            if (repo is not null && launch.Folder is { } folder)
            {
                branches.AddRange(await Worked(repo, folder, cancellationToken).ConfigureAwait(false));
            }
        }

        return branches;
    }

    // why only a worktree of an open: an attended launch without one works in the owner's own checkout, whose branch says nothing about this card
    private async ValueTask<List<CardBranch>> Worked(string repo, string folder, CancellationToken cancellationToken)
    {
        var name = Path.GetFileName(folder.TrimEnd('/'));
        if (!name.StartsWith(Opened, StringComparison.Ordinal))
        {
            return [];
        }

        List<CardBranch> branches = [new(repo, $"sindri/open/{name[Opened.Length..]}/work")];
        if (await tips.Current(folder, cancellationToken).ConfigureAwait(false) is { } on)
        {
            branches.Add(new CardBranch(repo, on));
        }

        return branches;
    }
}

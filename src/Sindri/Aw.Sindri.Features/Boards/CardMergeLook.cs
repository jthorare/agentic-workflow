using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Features.Boards;

/// <summary>A card's pull request as the forge holds it now, for the merge and for the question before it.</summary>
/// <param name="Pr">The pull request ('owner/name#42').</param>
/// <param name="Link">Its link.</param>
/// <param name="View">What the forge says.</param>
internal sealed record CardPull(string Pr, string Link, PullView View);

/// <summary>Finds a card's one pull request and says what keeps it from merging.</summary>
/// <param name="pulls">The forge.</param>
internal sealed class CardMergeLook(IPullRequests pulls)
{
    /// <summary>The card's one open pull request; with none open, the one that merged at <paramref name="head"/>.</summary>
    internal async ValueTask<Result<CardPull>> Find(BoardCardDetail detail, string? head, CancellationToken cancellationToken)
    {
        var open = new List<CardPull>();
        CardPull? merged = null;
        foreach (var pr in MergedCards.Linked(detail.History, detail.Card.PrimaryPr))
        {
            var link = PrWaitBlock.LinkOf(pr);
            var read = await pulls.Get(link, cancellationToken).ConfigureAwait(false);
            if (read.IsError)
            {
                return read.Error;   // why: an unread pull request may be the second open one
            }

            if (read.Value.State == PullState.Open)
            {
                open.Add(new CardPull(pr, link, read.Value));
            }
            else if (IsMergedAt(read.Value, head))
            {
                merged = new CardPull(pr, link, read.Value);
            }
        }

        return open switch
        {
            [var one] => one,
            [] when merged is not null => merged,
            [] => SindriErrors.MergeNotReady.With("The card has no open pull request; nothing was merged"),
            _ => SindriErrors.MergeNotReady.With("The card has more than one open pull request; nothing was merged (fix: merge them on GitHub)"),
        };
    }

    internal static bool IsMergedAt(PullView view, string? head) =>
        view.State == PullState.Merged && string.Equals(view.HeadSha, head, StringComparison.OrdinalIgnoreCase);

    /// <summary>Why the open pull request can't merge now, or null. A review is not asked for.</summary>
    // why: a press without a review is allowed until the owner says otherwise; a refusal for it belongs here
    internal static Error? Blocker(PullView view)
    {
        if (view.Draft)
        {
            return NotReady("This pull request is a draft");
        }

        if (view.Mergeable != true)
        {
            return NotReady(view.Mergeable is null ? "GitHub has not said yet whether it merges cleanly; try again" : "It has a conflict with its base branch");
        }

        return Checks(view);
    }

    // why: only a green run of this very head counts; no checks at all says nothing about it
    private static Error? Checks(PullView view) => view.Checks.State switch
    {
        _ when !string.Equals(view.Checks.Sha, view.HeadSha, StringComparison.OrdinalIgnoreCase) => NotReady("Its checks have not run on this head yet"),
        PullChecksState.Passing => null,
        PullChecksState.Failing => NotReady("A check failed"),
        PullChecksState.Pending => NotReady("Its checks are still running"),
        _ => NotReady("GitHub reports no checks on this head"),
    };

    private static Error NotReady(string why) => SindriErrors.MergeNotReady.With(why + "; nothing was merged");
}

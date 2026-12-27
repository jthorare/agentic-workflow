using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Features.Boards;

/// <summary>Merges a card's pull request at the head the owner saw (issue 6029). Only the owner's own call merges; an agent's never does.</summary>
internal sealed class MergeCardService(ICallerContextAccessor callers, IBoardCards cards, ICardAutomationGate gate, IPullRequests pulls, IReviewReceipts receipts, IApprovedProfile profile, TimeProvider clock)
    : IService<MergeCardRequest, MergeCardResponse>
{
    public async ValueTask<Result<MergeCardResponse>> Handle(MergeCardRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // why: before every read, so nobody but the owner learns or moves anything through this call
        if (callers.Current is not { } caller || !OwnerCaller.IsPerson(caller))
        {
            return SindriErrors.MergeNeedsOwner.With("Only the owner merges a pull request from Sindri; nothing was merged (fix: press Merge on the card in the app)");
        }

        if (request.Pull is not null || request.Card is null || !BoardCardId.TryFrom(request.Card, out var card))
        {
            return SindriErrors.InvalidInput.With("Name the card whose pull request to merge; a pull request without a card can't be merged yet");
        }

        // why: the card's lock makes two presses one merge
        return await gate.Owner(card, ct => Held(card, request.Head, caller.Actor, ct), cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<MergeCardResponse>> Held(BoardCardId card, string head, string actor, CancellationToken cancellationToken)
    {
        var read = await cards.Get(card, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { } detail)
        {
            return read.IsError ? read.Error : SindriErrors.CardNotFound.With($"No card {card.Value}");
        }

        var look = new CardMergeLook(pulls, receipts);
        var found = await look.Find(detail, head, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var pull = found.Value;
        var done = new MergeCardResponse(pull.Pr, head, new MergeAllowedBy(MergeAllowance.Press, actor, clock.GetUtcNow()), card.Value);
        if (CardMergeLook.IsMergedAt(pull.View, head))
        {
            return done;
        }

        if (!string.Equals(pull.View.HeadSha, head, StringComparison.OrdinalIgnoreCase))
        {
            return Moved();
        }

        var clear = await look.Clear(pull, cancellationToken).ConfigureAwait(false);
        return clear.IsError ? clear.Error : await Merge(pull, head, done).ConfigureAwait(false);
    }

    // why: no cancellation from here: a caller that hangs up must not turn a merge into an unknown one
    private async ValueTask<Result<MergeCardResponse>> Merge(CardMergeTarget pull, string head, MergeCardResponse done)
    {
        var live = await profile.Latest(CancellationToken.None).ConfigureAwait(false);
        if (live.IsError)
        {
            return live.Error;
        }

        var merged = await pulls.Merge(new PullMerge(pull.Link, Method(live.Value?.Profile.Workflow?.Pr?.MergeMethod), head), CancellationToken.None).ConfigureAwait(false);
        if (merged.IsError)
        {
            return await After(pull.Link, head, done, merged.Error).ConfigureAwait(false);
        }

        return merged.Value.Status switch
        {
            PullMergeStatus.Merged => done,
            PullMergeStatus.HeadMoved => Moved(),
            PullMergeStatus.Blocked or _ => await After(pull.Link, head, done, SindriErrors.MergeNotReady.With("GitHub refused the merge; nothing was merged (fix: look at the pull request)")).ConfigureAwait(false),
        };
    }

    // why: a lost answer, or a second merge from elsewhere, must not read as 'not merged'
    private async ValueTask<Result<MergeCardResponse>> After(string link, string head, MergeCardResponse done, Error why)
    {
        var again = await pulls.Get(link, CancellationToken.None).ConfigureAwait(false);
        if (again.IsError)
        {
            return SindriErrors.MergeUnknown.With("Sindri can't tell whether the pull request merged (fix: look at it on GitHub before you press again)");
        }

        return CardMergeLook.IsMergedAt(again.Value, head) ? done : why;
    }

    private static Error Moved() => SindriErrors.MergeHeadMoved.With("The pull request changed since you looked; nothing was merged (fix: look again, then press Merge)");

    private static PullMergeMethod Method(string? method) => method switch
    {
        "merge" => PullMergeMethod.Merge,
        "rebase" => PullMergeMethod.Rebase,
        _ => PullMergeMethod.Squash,
    };
}

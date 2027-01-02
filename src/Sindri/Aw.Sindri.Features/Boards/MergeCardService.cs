using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.Boards;

/// <summary>Merges a card's pull request at the head the owner saw (issue 6029). Only the owner's own call merges; an agent's never does.</summary>
[AwCommand]
internal sealed class MergeCardService(ICallerContextAccessor callers, ICardMergeCards cards, ICardAutomationGate gate, IPullRequests pulls, IApprovedProfile profile, TimeProvider clock, CardMergeLook look)
    : IService<MergeCardRequest, MergeCardResponse>
{
    private const int MaxReason = 200;

    public async ValueTask<Result<MergeCardResponse>> Handle(MergeCardRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // why: before every read, so nobody but the owner (at this computer or on a paired device) learns or moves anything through this call
        if (callers.Current is not { } caller || !OwnerCaller.IsPerson(caller))
        {
            return SindriErrors.MergeNeedsOwner.With("Only the owner merges a pull request from Sindri; nothing was merged (fix: press Merge on the card in the app)");
        }

        if (request.Pull is null || request.Base is null || request.Card is null || !BoardCardId.TryFrom(request.Card, out var card))
        {
            return SindriErrors.InvalidInput.With("Name the card, and the pull request and base branch that were shown; a pull request without a card can't be merged yet");
        }

        // why: the card's lock makes two presses one merge
        return await gate.Owner(card, ct => Held(card, request, caller.Actor, ct), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Merges for a workflow step whose permission <see cref="WorkflowBoardCardMerger"/> checked. Unlike a press it never merges past a missing review.</summary>
    /// <param name="ask">What to merge, and what allows it.</param>
    /// <param name="cancellationToken">Cancels the checks.</param>
    /// <returns>The merge, or why nothing merged.</returns>
    internal ValueTask<Result<MergeCardResponse>> ForWorkflow(WorkflowMergeAsk ask, CancellationToken cancellationToken) =>
        gate.Automated(ask.Card, (row, ct) => HeldForWorkflow(row, ask, ct), cancellationToken);

    private async ValueTask<Result<MergeCardResponse>> HeldForWorkflow(BoardCardRow row, WorkflowMergeAsk ask, CancellationToken cancellationToken)
    {
        var proven = ask.Proven(row);
        if (proven.IsError)
        {
            return proven.Error;
        }

        var read = await cards.Get(ask.Card, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { } detail)
        {
            return read.IsError ? read.Error : SindriErrors.CardNotFound.With($"No card {ask.Card.Value}");
        }

        var found = await look.Find(detail, ask.Head, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var pull = found.Value;
        var done = new MergeCardResponse(pull.Pr, ask.Head, ask.AllowedBy, ask.Card.Value);
        if (CardMergeLook.IsMergedAt(pull.View, ask.Head))
        {
            return done with { AlreadyMerged = true };
        }

        if (!string.Equals(pull.View.HeadSha, ask.Head, StringComparison.OrdinalIgnoreCase))
        {
            return Moved();
        }

        var clear = await ClearForWorkflow(detail, pull, cancellationToken).ConfigureAwait(false);
        return clear.IsError ? clear.Error
            : clear.Value.Unfinished ? SindriErrors.MergeReviewHeld.With("No finished review covers this head; nothing was merged")
            : await MergeAndRecord(new Press(ask.Card, pull, done, Unreviewed: false)).ConfigureAwait(false);
    }

    // why the base: a press names the base it was shown, and a workflow shows nobody one, so an agent could point the proven head at another branch
    private async ValueTask<Result<CardMergeReview>> ClearForWorkflow(BoardCardDetail detail, CardMergeTarget pull, CancellationToken cancellationToken)
    {
        if (!BoardPr.TryParse(pull.Pr, out var slug, out _) || slug.Split('/') is not [var owner, var name])
        {
            return SindriErrors.MergeNotReady.With($"'{pull.Pr}' is no pull request; nothing was merged");
        }

        var usual = await pulls.DefaultBranch(new PullRepo(new Uri(pull.Link).Host, owner, name), cancellationToken).ConfigureAwait(false);
        return usual.IsError ? usual.Error
            : !string.Equals(usual.Value, pull.View.Base, StringComparison.Ordinal)
                ? SindriErrors.MergeNotReady.With(
                    $"It goes into '{pull.View.Base}', and a workflow merges only into '{usual.Value}'; "
                    + "nothing was merged (fix: press Merge on the card in the app)")
            : await look.Clear(detail, pull, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<MergeCardResponse>> Held(BoardCardId card, MergeCardRequest request, string actor, CancellationToken cancellationToken)
    {
        var head = request.Head;
        var read = await cards.Get(card, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { } detail)
        {
            return read.IsError ? read.Error : SindriErrors.CardNotFound.With($"No card {card.Value}");
        }

        var found = await look.Find(detail, head, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var pull = found.Value;
        var done = new MergeCardResponse(pull.Pr, head, new MergeAllowedBy(MergeAllowance.Press, actor, clock.GetUtcNow()), card.Value);
        var shown = string.Equals(pull.Pr, request.Pull, StringComparison.OrdinalIgnoreCase);
        if (shown && CardMergeLook.IsMergedAt(pull.View, head))
        {
            return done with { AlreadyMerged = true };
        }

        // why: the card's pull request may have changed since the question; only the one that was shown merges
        if (!shown || !Stands(pull.View, request))
        {
            return Moved();
        }

        var unreviewed = await Unreviewed(request, detail, pull, cancellationToken).ConfigureAwait(false);
        return unreviewed.IsError ? unreviewed.Error : await MergeAndRecord(new Press(card, pull, done, unreviewed.Value)).ConfigureAwait(false);
    }

    // whether this merge is one without a finished review; why: that is the owner's own choice, so the press says they saw that there is none
    private async ValueTask<Result<bool>> Unreviewed(MergeCardRequest request, BoardCardDetail detail, CardMergeTarget pull, CancellationToken cancellationToken)
    {
        var clear = await look.Clear(detail, pull, cancellationToken).ConfigureAwait(false);
        if (clear.IsError)
        {
            return clear.Error;
        }

        return clear.Value.Unfinished && !request.Unreviewed
            ? SindriErrors.MergeReviewHeld.With("The review is not done; nothing was merged (fix: look again, then press Merge)")
            : clear.Value.Unfinished;
    }

    // why: no cancellation from here: a caller that hangs up must not turn a merge into an unknown one
    private async ValueTask<Result<MergeCardResponse>> MergeAndRecord(Press press)
    {
        var method = await LiveMethod().ConfigureAwait(false);
        if (method.IsError)
        {
            return method.Error;
        }

        var (pull, done) = (press.Pull, press.Done);
        var merged = await pulls.Merge(new PullMerge(pull.Link, method.Value, done.Head), CancellationToken.None).ConfigureAwait(false);
        var unanswered = merged.IsError && string.Equals(merged.Error.Code, SindriErrors.ForgeUnavailable.Code, StringComparison.Ordinal);

        // why: a forge that refused and then reads as merged was merged by somebody else
        var elsewhere = done with { AlreadyMerged = true };
        var result = merged.IsError
            ? await After(pull.Link, done.Head, unanswered ? done : elsewhere, Said(merged.Error)).ConfigureAwait(false)
            : merged.Value.Status switch
            {
                PullMergeStatus.Merged => done,
                PullMergeStatus.HeadMoved => Moved(),
                PullMergeStatus.Blocked or _ => await After(pull.Link, done.Head, elsewhere, Refused(merged.Value.Reason)).ConfigureAwait(false),
            };
        await Record(press, result, unanswered).ConfigureAwait(false);
        return result;
    }

    private async ValueTask<Result<PullMergeMethod>> LiveMethod()
    {
        var live = await profile.Latest(CancellationToken.None).ConfigureAwait(false);
        return live.IsError ? live.Error : Method(MethodName(live.Value?.Profile.Workflow?.Pr?.MergeMethod));
    }

    // why: GitHub has or may have the merge, so a line that can't be written must not change what the press says
    private async ValueTask Record(Press press, Result<MergeCardResponse> result, bool unanswered)
    {
        var (by, pull) = (press.Done.AllowedBy, press.Done.Pull);
        if (result.IsSuccess && !result.Value.AlreadyMerged)
        {
            _ = await cards.RecordMerge(new BoardCardMerged(press.Card, pull, press.Done.Head, by.How, by.Actor, by.At, press.Unreviewed), CancellationToken.None).ConfigureAwait(false);
        }
        else if (!result.IsSuccess && unanswered)
        {
            _ = await cards.RecordUnansweredMerge(new BoardCardMergeUnanswered(press.Card, pull, press.Done.Head, by.How, by.Actor, by.At, press.Unreviewed), CancellationToken.None).ConfigureAwait(false);
        }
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

    // why: with no answer GitHub may still be merging, so a pull request that reads as open proves nothing yet
    private static Error Said(Error error)
    {
        if (string.Equals(error.Code, SindriErrors.ForgeUnavailable.Code, StringComparison.Ordinal))
        {
            return SindriErrors.MergeUnknown.With("GitHub did not answer the merge, so it isn't known yet whether it merged; Sindri asks GitHub again (fix: look at the card again in a moment)");
        }

        return string.Equals(error.Code, SindriErrors.ForgeRepoRefused.Code, StringComparison.Ordinal)
            ? SindriErrors.ForgeRepoRefused.With("GitHub does not let Sindri's token merge in this repository; nothing was merged (fix: give the token write access to it, or merge it on GitHub)")
            : error;
    }

    // why: the reason is the forge's own text, so it is shown on one line and cut short
    private static Error Refused(string? reason)
    {
        var line = new string([.. (reason ?? string.Empty).Take(MaxReason).Select(static c => char.IsControl(c) ? ' ' : c)]).Trim().TrimEnd('.');
        var why = line.Length == 0 ? string.Empty : ": " + line;
        return SindriErrors.MergeNotReady.With($"GitHub refused the merge{why}; nothing was merged (fix: look at the pull request)");
    }

    private static bool Stands(PullView view, MergeCardRequest request) =>
        string.Equals(view.Base, request.Base, StringComparison.Ordinal) && string.Equals(view.HeadSha, request.Head, StringComparison.OrdinalIgnoreCase);

    private static Error Moved() => SindriErrors.MergeHeadMoved.With("The pull request changed since you looked; nothing was merged (fix: look again, then press Merge)");

    /// <summary>The method the setting means: 'merge', 'rebase', or 'squash' for anything else.</summary>
    internal static string MethodName(string? setting) => setting switch
    {
        "merge" => "merge",
        "rebase" => "rebase",
        _ => "squash",
    };

    private static PullMergeMethod Method(string method) => method switch
    {
        "merge" => PullMergeMethod.Merge,
        "rebase" => PullMergeMethod.Rebase,
        _ => PullMergeMethod.Squash,
    };

    private sealed record Press(BoardCardId Card, CardMergeTarget Pull, MergeCardResponse Done, bool Unreviewed);
}

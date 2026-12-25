using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The last workflow step's agent of a card whose runs are all over (issue 6752, docs/teams/linux/seams.md section 1, step 7). Its conversation goes on
/// as a session of the card; the finished run stays as it is. Asked only after the card's own conversation gave nothing.
/// </summary>
internal sealed class CardStepResume(IViewReader views)
{
    private const string Agent = "claude-code";

    /// <summary>The step's agent: gone and able to go on, or not proven gone; null when there is nothing to continue.</summary>
    internal async ValueTask<Result<CardConversation?>> Find(BoardCardDetail card, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        var runs = await CardRunIndex.Fresh(views, cancellationToken).ConfigureAwait(false);
        if (listed.IsError || runs.IsError)
        {
            return listed.IsError ? listed.Error : runs.Error;
        }

        // why: an open run may start its next step at any moment, and nothing proves a linked session gone that Sindri did not start
        var ofCard = runs.Value.Of(card.Card.Id.Value);
        if (ofCard.Any(static r => CardReplyTargets.IsOpen(r.Status)) || !CardSessionLinks.Of(card).All(id => listed.Value.Any(l => CardSessionLinks.Names(l, [id]))))
        {
            return Results.Success<CardConversation?>(value: null);
        }

        var mine = ofCard.Select(static r => r.Id.Value).ToHashSet(StringComparer.Ordinal);
        var last = listed.Value.Where(l => l.StartedProcess && l.Step.Run is { } run && mine.Contains(run)).OrderByDescending(static l => l.Sequence).FirstOrDefault();
        return Results.Success(last is null ? null : Proven(last));
    }

    private static CardConversation? Proven(LaunchRow last)
    {
        if (last.Ended is not { Reason: SessionEndReason.Exit or SessionEndReason.Limit })
        {
            return new CardConversation(last.Id.Value, Gone: null);
        }

        return last.ResumableId is null || !string.Equals(last.Target.Value, Agent, StringComparison.Ordinal) ? null : new CardConversation(last.Id.Value, last);
    }
}

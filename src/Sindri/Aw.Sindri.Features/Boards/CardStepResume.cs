using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The last workflow step's agent of a card (issue 6752, docs/teams/linux/seams.md section 1, step 7). Once the card's runs are over, its
/// conversation goes on as a session of the card; the finished run stays as it is. Asked only after the card's own conversation gave nothing.
/// </summary>
internal sealed class CardStepResume(IViewReader views)
{
    private const string Agent = "claude-code";

    /// <summary>
    /// The step's agent: gone and able to go on, not proven gone, or ended as idle in a run that hasn't closed yet; null when there is nothing to
    /// continue.
    /// </summary>
    internal async ValueTask<Result<CardConversation?>> Find(BoardCardDetail card, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        var runs = await CardRunIndex.Fresh(views, cancellationToken).ConfigureAwait(false);
        if (listed.IsError || runs.IsError)
        {
            return listed.IsError ? listed.Error : runs.Error;
        }

        // why: nothing proves a linked session gone that Sindri did not start
        if (!CardSessionLinks.Of(card).All(id => listed.Value.Any(l => CardSessionLinks.Names(l, [id]))))
        {
            return Results.Success<CardConversation?>(value: null);
        }

        var ofCard = runs.Value.Of(card.Card.Id.Value);
        var open = ofCard.Where(static r => CardReplyTargets.IsOpen(r.Status)).Select(static r => r.Id.Value).ToHashSet(StringComparer.Ordinal);
        var mine = ofCard.Select(static r => r.Id.Value).ToHashSet(StringComparer.Ordinal);
        var last = listed.Value.Where(l => l.StartedProcess && l.Step.Run is { } run && mine.Contains(run)).OrderByDescending(static l => l.Sequence).FirstOrDefault();
        if (last is null)
        {
            return Results.Success<CardConversation?>(value: null);
        }

        return Results.Success(open.Count > 0 ? Waiting(last, open) : Proven(last));
    }

    // why: an open run may start its next step at any moment. Right after an idle end the run has only not closed yet, so a message waits for that
    private static CardConversation? Waiting(LaunchRow last, HashSet<string> open) =>
        last is { Ended.Reason: SessionEndReason.Idle, Step.Run: { } run } && open.Contains(run) ? new CardConversation(last.Id.Value, Gone: null) { Closing = true } : null;

    private static CardConversation? Proven(LaunchRow last)
    {
        if (last.Live || last.Ended is not { Reason: SessionEndReason.Exit or SessionEndReason.Limit or SessionEndReason.Idle })
        {
            return new CardConversation(last.Id.Value, Gone: null);
        }

        return last.ResumableId is null || !string.Equals(last.Target.Value, Agent, StringComparison.Ordinal) ? null : new CardConversation(last.Id.Value, last);
    }
}

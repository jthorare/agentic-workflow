using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The last workflow step's agent of a card (issue 6752, docs/teams/linux/seams.md section 1, step 7). Once the card's runs are over, its
/// conversation goes on as a session of the card; the finished run stays as it is. Asked only after the card's own conversation gave nothing.
/// </summary>
internal sealed class CardStepResume(IBoardViewReader views, CardAgentProof proof)
{
    private const int MostResumes = 10;

    /// <summary>
    /// The step's agent: gone and able to go on, not proven gone, or ended as idle in a run that hasn't closed yet; null when there is nothing to
    /// continue.
    /// </summary>
    internal ValueTask<Result<CardConversation?>> Find(BoardCardDetail card, CancellationToken cancellationToken) => Find(card, besideForeign: false, cancellationToken);

    /// <inheritdoc cref="CardAgentResume.Find(BoardCardDetail, bool, CancellationToken)"/>
    internal async ValueTask<Result<CardConversation?>> Find(BoardCardDetail card, bool besideForeign, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        var runs = await CardRunIndex.Fresh(views, cancellationToken).ConfigureAwait(false);
        if (listed.IsError || runs.IsError)
        {
            return listed.IsError ? listed.Error : runs.Error;
        }

        var ofCard = runs.Value.Of(card.Card.Id.Value);
        if (Last(card, listed.Value, (ofCard.Select(static r => r.Id.Value).ToHashSet(StringComparer.Ordinal), besideForeign)) is not { } last)
        {
            return Results.Success<CardConversation?>(value: null);
        }

        var open = ofCard.Where(static r => CardReplyTargets.IsOpen(r.Status)).Select(static r => r.Id.Value).ToHashSet(StringComparer.Ordinal);
        return Results.Success(open.Count > 0 ? Waiting(last, open) : Proven(last));
    }

    // the newest agent of the card's runs that may still be the card's: none beside a session Sindri did not start, and none once an agent of the
    // card's own came after it
    private LaunchRow? Last(BoardCardDetail card, IReadOnlyList<LaunchRow> launches, (HashSet<string> Runs, bool BesideForeign) at)
    {
        var links = CardSessionLinks.Of(card);

        // why: nothing proves a linked session gone that Sindri did not start
        var step = NewestStep(launches, at.Runs);
        return step is null || (!at.BesideForeign && !links.All(id => launches.Any(l => CardSessionLinks.Names(l, [id])) || Unasked(step, id))) || OwnAfter(step, launches, links) ? null : step;
    }

    // why: a resume is linked before it is asked for, so after a restart between the two the card links a session that never was one
    private static bool Unasked(LaunchRow step, string link) =>
        Enumerable.Range(0, MostResumes).Any(attempt => string.Equals(link, LaunchSessionName.For(CardAgentResume.Id(step.Id, attempt)), StringComparison.Ordinal));

    private static LaunchRow? NewestStep(IReadOnlyList<LaunchRow> launches, HashSet<string> runs) =>
        launches.Where(l => l.StartedProcess && l.Step.Run is { } run && runs.Contains(run)).MaxBy(static l => l.Sequence);

    // why: a newer agent of the card's own (started or starting, never a resume of a step) has the card: an older step's agent never takes its place
    private bool OwnAfter(LaunchRow step, IReadOnlyList<LaunchRow> launches, HashSet<string> links) =>
        launches.Any(l => ((l.StartedProcess && string.IsNullOrEmpty(l.Step.Run)) || (LaunchRules.InFlight(l, proof.Now) && !ResumeChain.OfAStep(l, launches)))
            && l.Sequence > step.Sequence && CardSessionLinks.Names(l, links));

    // why: an open run may start its next step at any moment. Right after an idle end the run has only not closed yet, so a message waits for that
    private static CardConversation? Waiting(LaunchRow last, HashSet<string> open) =>
        last is { Ended.Reason: SessionEndReason.Idle, Step.Run: { } run } && open.Contains(run) ? new CardConversation(last.Id.Value, Gone: null) { Closing = true, Provider = last.Target.Value } : null;

    private CardConversation? Proven(LaunchRow last)
    {
        if (!proof.Revivable(last))
        {
            return new CardConversation(last.Id.Value, Gone: null) { Provider = last.Target.Value };
        }

        return last.ResumableId is null || !proof.CanResume(last) ? null : new CardConversation(last.Id.Value, last) { Provider = last.Target.Value };
    }
}

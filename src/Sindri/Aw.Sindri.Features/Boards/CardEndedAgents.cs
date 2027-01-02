using System.Collections.Frozen;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The cards whose agent ended and can be resumed, each with why a Resume would be refused, so the board says it before a card is opened. It asks most of the questions of the card's seat (<see cref="CardSeats"/>)
/// about what the board read already holds, so it can differ from the seat; an ended card costs a few file checks. When in doubt a card is left out.
/// </summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardEndedAgents(CardAgentProof proof, CardRunIndex runs, SilentLaunches silent, ICardWakes wakes, CardWakeTurns? turns = null)
{
    public async ValueTask<Result<IReadOnlyDictionary<BoardCardId, CardSeatRefusal?>>> Of(IViewReader views, IReadOnlyList<BoardCardRow> cards, CardLaunches launched, CancellationToken cancellationToken)
    {
        var linked = cards.Where(c => !c.HandsOff && !c.Archived && launched.Links.ContainsKey(c.Id)).ToList();
        if (linked.Count == 0)
        {
            return FrozenDictionary<BoardCardId, CardSeatRefusal?>.Empty;
        }

        var listed = await runs.Read(views, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var ended = new List<BoardCardId>();
        foreach (var card in linked)
        {
            // why: an open run may start its next step at any moment
            if (!listed.Value.Of(card.Id.Value).Any(static r => CardReplyTargets.IsOpen(r.Status))
                && Resumes(launched.Launches, launched.Links[card.Id]) is { } gone
                && !await silent.Is(gone, proof, cancellationToken).ConfigureAwait(false))   // why: an agent that wrote no conversation has nothing to resume
            {
                ended.Add(card.Id);
            }
        }

        return await WithRefusals(ended, cancellationToken).ConfigureAwait(false);
    }

    // why: one read for all cards; without it nothing says whether a Resume would be refused, so none of them reads as ended
    private async ValueTask<Result<IReadOnlyDictionary<BoardCardId, CardSeatRefusal?>>> WithRefusals(List<BoardCardId> ended, CancellationToken cancellationToken)
    {
        if (ended.Count == 0)
        {
            return FrozenDictionary<BoardCardId, CardSeatRefusal?>.Empty;
        }

        var uncertain = await wakes.Uncertain(cancellationToken).ConfigureAwait(false);
        if (uncertain.IsError)
        {
            return FrozenDictionary<BoardCardId, CardSeatRefusal?>.Empty;
        }

        return ended.ToDictionary(static card => card, card => CardWakeSentences.Held(card, [.. uncertain.Value.Where(w => w.Card == card)], turns));
    }

    /// <summary>The ended launch of the card that a Resume would go on with, or null.</summary>
    internal LaunchRow? Resumes(CardLaunches launched, BoardCardId card) =>
        launched.Links.TryGetValue(card, out var ids) ? Resumes(launched.Launches, ids) : null;

    // the ended launch whose conversation the card's seat would offer to resume, or null
    private LaunchRow? Resumes(IReadOnlyList<LaunchRow> launches, HashSet<string> ids)
    {
        var followed = CardSessionLinks.Follow(launches, ids);
        var last = CardAgentResume.Last(launches, ids, proof);
        if (last is null || followed.Any(l => CardLaunches.Alive(l, proof.Now)))
        {
            return null;
        }

        // why: only the card's last agent, with all links Sindri's, is what a wake resumes; elsewhere the seat offers no route
        return !CardAgentResume.Foreign(launches, ids).Any() && CardAgentResume.Proven(last, proof) is { Gone: { } gone } && proof.Over(gone) && NotAskedFor(launches, gone) ? gone : null;
    }

    // false while a resume starts or runs, and once one found the conversation lost
    private static bool NotAskedFor(IReadOnlyList<LaunchRow> launches, LaunchRow last)
    {
        for (var attempt = 0; ; attempt++)
        {
            var launch = CardAgentResume.Id(last.Id, attempt);
            var row = launches.FirstOrDefault(l => l.Id == launch);
            if (row is null)
            {
                return true;
            }

            if (CardAgentResume.Asked(launch, row) is not null)
            {
                return false;
            }
        }
    }
}

using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Reads who holds a card before a switch of its agent, and who is on the way after it (issue 5696).</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardSwitchSeat(IBoardViewReader views, IBoardLedger ledger, IProjectorStatus status,
    CardOwnAgents own, CardAgentProof proof, CardFirstLook look, ICardWakes wakes)
{
    private static readonly TimeSpan _shown = TimeSpan.FromSeconds(2);

    /// <summary>The card's own agent, never a workflow step's and never a session that a person linked.</summary>
    internal async ValueTask<Result<CardSwitchHolder>> Holder(BoardCardDetail card, CancellationToken cancellationToken)
    {
        var runs = await CardRunIndex.Fresh(views, cancellationToken).ConfigureAwait(false);
        var owned = runs.IsError ? runs.Error : await own.Of(card, cancellationToken).ConfigureAwait(false);
        var listed = owned.IsError ? owned.Error : await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        if (runs.Value.Of(card.Card.Id.Value).Any(static r => CardReplyTargets.IsOpen(r.Status)))
        {
            return new CardSwitchHolder(Starting: false, Old: null, Beside: null);
        }

        var starting = owned.Value.Any(o => o.Row is null || LaunchRules.InFlight(o.Row, proof.Now));
        return Of(card, starting, [.. owned.Value.Select(static o => o.Row).OfType<LaunchRow>()], listed.Value);
    }

    private static CardSwitchHolder Of(BoardCardDetail card, bool starting, IReadOnlyList<LaunchRow> owned, IReadOnlyList<LaunchRow> launches)
    {
        // why: a person may have resumed the agent from its item, and that session is the one that works in the folder now
        var ids = owned.Select(static o => o.Id).ToHashSet();
        var talks = owned.Select(static o => o.ResumableId).OfType<Core.Ids.SessionId>().ToHashSet();
        var ran = CardSessionLinks.Follow(launches, CardSessionLinks.Of(card)).Where(static l => l.StartedProcess).ToList();
        var old = ran.Where(l => (ids.Contains(l.Id) || (l.ResumableId is { } talk && talks.Contains(talk))) && !ResumeChain.OfAStep(l, launches))
            .OrderByDescending(static l => l.Live).ThenByDescending(static l => l.Sequence).FirstOrDefault();
        return new CardSwitchHolder(starting, old, ran.Find(l => l.Live && l.Id != old?.Id));
    }

    /// <summary>The answer for a message that waits for the new agent of a switch, or null when none is on its way.</summary>
    internal async ValueTask<Result<CardAgentTold>?> Arriving(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken)
    {
        var coming = await look.Arriving(card.Card.Id, cancellationToken).ConfigureAwait(false);
        if (coming.IsError || coming.Value is not { } arriving)
        {
            return coming.IsError ? coming.Error : (Result<CardAgentTold>?)null;
        }

        if (message.Payload.Length == 0)
        {
            return CardFirstAgent.Same(message, arriving.Launch.Value, arriving.Provider) with { Started = true };
        }

        var kept = await wakes.Add(message with { Launch = arriving.Launch.Value }, cancellationToken).ConfigureAwait(false);
        return kept.IsError ? kept.Error : new CardAgentTold(kept.Value.Wake, arriving.Launch.Value, Run: null, Node: null, CardWakeSentences.Waiting) { Provider = arriving.Provider };
    }

    /// <summary>Waits a moment for the views to show the stop and the start, so the next message under the card's lock doesn't see the old agent.</summary>
    internal async ValueTask Shown(CancellationToken cancellationToken)
    {
        var head = await ledger.Head(cancellationToken).ConfigureAwait(false);
        if (head.IsSuccess)
        {
            _ = await status.WaitFor(head.Value, _shown, cancellationToken).ConfigureAwait(false);
        }
    }
}

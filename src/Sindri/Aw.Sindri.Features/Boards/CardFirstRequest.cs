using Aw.Context.Core.Trust;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Features.Boards;

/// <summary>Asks the launcher for a card's first agent (issue 6086): the work item when it is new, and the open of it.</summary>
internal sealed class CardFirstRequest(ILedgerStore ledger, EventFactory events, HeldLease held, OpenRequests opening)
{
    /// <summary>Appends the request.</summary>
    /// <param name="card">The card.</param>
    /// <param name="at">The repo, the work item, the launch, the agent, and whether the card keeps a new choice.</param>
    /// <param name="words">The first message, the instructions, the wake's request id the ids of the messages the first message holds, and the card as data for the file beside a skill line, else null.</param>
    /// <param name="scrub">Redacts.</param>
    /// <param name="cancellationToken">Cancels the appends.</param>
    internal async ValueTask<Result<Unit>> Send(BoardCardDetail card, (FirstPlace Place, LaunchId Launch, string Agent, bool Chosen) at, (string Say, string Brief, string Request, IReadOnlyList<string> Carries, string? Card) words, Func<string, string> scrub, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var (place, launch, agent, chosen) = at;
        var kept = chosen ? await Keep(card, agent, words.Request, grant, cancellationToken).ConfigureAwait(false) : Unit.Value;
        if (kept.IsError)
        {
            return kept.Error;
        }

        using var turn = await opening.Turn(cancellationToken).ConfigureAwait(false);
        var item = place.Item;
        var created = new ItemCreated(CommandId.From(Guid.Parse(words.Request)), item, scrub(UntrustedFence.Cap(card.Card.Title)), place.Repo, Link: null, Body: null, Owner: null);
        var made = place.Exists
            ? null
            : await ledger.Append(events.Entry(EventTypes.ItemCreated, created, $"{EventTypes.ItemCreated}:{item.Value}", item.Value), grant, cancellationToken).ConfigureAwait(false);
        var brief = scrub(words.Brief);
        // why: only Claude Code takes instructions beside its first message, so another agent reads them in it
        var say = string.Equals(agent, CardAgents.Claude, StringComparison.Ordinal) ? words.Say : words.Say + "\n\n" + brief;
        var requested = new ItemOpenRequested(launch, item, LaunchMode.Open, AgentId.From(agent), chosen ? "click" : "default") { Card = card.Card.Id, CardKnown = true, Say = say, Brief = brief, CardFile = words.Card, Carries = words.Carries, NoViewer = true };
        var appended = made is { IsError: true } failed ? failed : await ledger.Append(events.Entry(EventTypes.ItemOpenRequested, requested, CardFirstLook.Key(launch), item.Value), grant, cancellationToken).ConfigureAwait(false);
        if (appended.IsError)
        {
            return appended.Error;
        }

        opening.Note(item, launch);
        return Unit.Value;
    }

    private async ValueTask<Result<Unit>> Keep(BoardCardDetail card, string agent, string request, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var set = new BoardCardDetailsSet(card.Card.Id, Notes: null, Priority: null, Due: null, Labels: null, agent);
        var appended = await ledger.Append(events.Entry(EventTypes.BoardCardDetailsSet, set, $"{EventTypes.BoardCardDetailsSet}:{card.Card.Id.Value}:{request}"), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }
}

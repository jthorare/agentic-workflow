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
    /// <summary>The agent of a card's first agent, whatever the repo's default is.</summary>
    internal const string Agent = "claude-code";

    /// <summary>Appends the request.</summary>
    /// <param name="card">The card.</param>
    /// <param name="at">The repo, the work item and the launch.</param>
    /// <param name="words">The first message, the instructions, the wake's request id the ids of the messages the first message holds, and the card as data for the file beside a skill line, else null.</param>
    /// <param name="scrub">Redacts.</param>
    /// <param name="cancellationToken">Cancels the appends.</param>
    internal async ValueTask<Result<Unit>> Send(BoardCardDetail card, (FirstPlace Place, LaunchId Launch) at, (string Say, string Brief, string Request, IReadOnlyList<string> Carries, string? Card) words, Func<string, string> scrub, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var (place, launch) = at;
        using var turn = await opening.Turn(cancellationToken).ConfigureAwait(false);
        var item = place.Item;
        var created = new ItemCreated(CommandId.From(Guid.Parse(words.Request)), item, scrub(UntrustedFence.Cap(card.Card.Title)), place.Repo, Link: null, Body: null, Owner: null);
        var made = place.Exists
            ? null
            : await ledger.Append(events.Entry(EventTypes.ItemCreated, created, $"{EventTypes.ItemCreated}:{item.Value}", item.Value), grant, cancellationToken).ConfigureAwait(false);
        var requested = new ItemOpenRequested(launch, item, LaunchMode.Open, AgentId.From(Agent), "default") { Card = card.Card.Id, CardKnown = true, Say = words.Say, Brief = scrub(words.Brief), CardFile = words.Card, Carries = words.Carries, NoViewer = true };
        var appended = made is { IsError: true } failed ? failed : await ledger.Append(events.Entry(EventTypes.ItemOpenRequested, requested, CardFirstLook.Key(launch), item.Value), grant, cancellationToken).ConfigureAwait(false);
        if (appended.IsError)
        {
            return appended.Error;
        }

        opening.Note(item, launch);
        return Unit.Value;
    }
}

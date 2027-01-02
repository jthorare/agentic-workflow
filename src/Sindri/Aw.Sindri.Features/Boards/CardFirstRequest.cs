using Aw.Context.Core.Trust;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Features.Boards;

/// <summary>Asks the launcher for a card's first agent (issue 6086): the work item when it is new, and the open of it.</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardFirstRequest(IBoardLedger ledger, EventFactory events, HeldLease held, OpenRequests opening, CardBriefing? briefing = null)
{
    /// <summary>Appends the request.</summary>
    /// <param name="card">The card.</param>
    /// <param name="at">The repo, the work item, the launch, the agent, whether the card keeps a new choice, the launch whose worktree it takes over, else null, the chosen model, else null, and the chosen effort, else null.</param>
    /// <param name="words">The first message, the instructions, the wake's request id the ids of the messages the first message holds, and the card as data for the file beside a skill line, else null, and the stamp of the message.</param>
    /// <param name="scrub">Redacts.</param>
    /// <param name="cancellationToken">Cancels the appends.</param>
    internal async ValueTask<Result<Unit>> Send(BoardCardDetail card, (FirstPlace Place, LaunchId Launch, string Agent, bool Chosen, LaunchId? From, string? Model, string? Effort) at, (string Say, string Brief, string Request, IReadOnlyList<string> Carries, string? Card, string Stamp) words, Func<string, string> scrub, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var (place, launch, agent, chosen, from, model, effort) = at;
        using var turn = await opening.Turn(cancellationToken).ConfigureAwait(false);
        var item = place.Item;
        var created = new ItemCreated(CommandId.From(Guid.Parse(words.Request)), item, scrub(UntrustedFence.Cap(card.Card.Title)), place.Repo, Link: null, Body: null, Owner: null);
        var made = place.Exists
            ? null
            : await ledger.Append(events.Entry(EventTypes.ItemCreated, created, $"{EventTypes.ItemCreated}:{item.Value}", item.Value), grant, cancellationToken).ConfigureAwait(false);
        var column = await Column(card, agent, words.Card is null ? null : words.Stamp, cancellationToken).ConfigureAwait(false);
        var brief = scrub(words.Brief);
        var requested = new ItemOpenRequested(launch, item, LaunchMode.Open, AgentId.From(agent), chosen ? "click" : "default") { Card = card.Card.Id, CardKnown = true, Say = words.Say, Brief = brief, CardFile = words.Card, ColumnBrief = column?.Text, Carries = words.Carries, NoViewer = true, TakesOverFrom = from, Model = model, Effort = effort };
        var appended = made is { IsError: true } failed ? failed : await ledger.Append(events.Entry(EventTypes.ItemOpenRequested, requested, CardFirstLook.Key(launch), item.Value), grant, cancellationToken).ConfigureAwait(false);
        if (appended.IsError)
        {
            return appended.Error;
        }

        opening.Note(item, launch);
        if (briefing is not null)
        {
            await briefing.Went(card.Card.Id, launch, column).ConfigureAwait(false);
        }

        return Unit.Value;
    }

    // why: only Claude Code's prompt hook can bring the brief; another agent reads it with board_card_get
    private async ValueTask<CardBrief?> Column(BoardCardDetail card, string agent, string? line, CancellationToken cancellationToken) =>
        briefing is null || !string.Equals(agent, LaunchTargetChoice.Fallback.Value, StringComparison.Ordinal)
            ? null
            : await briefing.ForOpening(card, line, cancellationToken).ConfigureAwait(false);

    /// <summary>Puts a person's choice on the card; nothing to do without one.</summary>
    internal async ValueTask<Result<Unit>> Keep(BoardCardDetail card, string agent, bool chosen, string request, CancellationToken cancellationToken)
    {
        if (!chosen)
        {
            return Unit.Value;
        }

        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var set = new BoardCardDetailsSet(card.Card.Id, Notes: null, Priority: null, Due: null, Labels: null, agent);
        var appended = await ledger.Append(events.Entry(EventTypes.BoardCardDetailsSet, set, $"{EventTypes.BoardCardDetailsSet}:{card.Card.Id.Value}:{request}"), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }
}

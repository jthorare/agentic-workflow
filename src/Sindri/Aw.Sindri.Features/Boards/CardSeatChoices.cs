using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.Boards;

/// <summary>A card's seat with the agents a person can choose for its next Start (issue 6916): which are offered, and why one can't be picked here.</summary>
internal sealed class CardSeatChoices(ICardSeats seats, IAgentCatalog catalog, IStartChecks checks, AgentPicker picker) : ICardSeats
{
    // in the order of the list
    private static readonly string[] _offered = ["antigravity", CardAgents.Claude, "codex"];

    public async ValueTask<Result<CardAgentSeat>> Read(BoardCardDetail card, CancellationToken cancellationToken)
    {
        var read = await seats.Read(card, cancellationToken).ConfigureAwait(false);

        // why: a choice is offered only where the next Start opens a new conversation; a resume keeps its own agent
        if (read.IsError || read.Value is not { Route: "wake", Resumable: false, Occupant: "none", State: "none" or "ended" })
        {
            return read;
        }

        var offered = await Offered(card.Card.Agent ?? read.Value.Kept, catalog, checks, picker, cancellationToken).ConfigureAwait(false);
        return offered.IsError ? offered.Error : read.Value with { Choices = offered.Value };
    }

    /// <summary>Why <paramref name="ready"/> can't start: 'not installed' or 'not signed in'; null when it can.</summary>
    internal static string? Lacks(AgentReadiness? ready) => ready switch
    {
        { Installed: true, SignedIn: true } => null,
        { Installed: true } => "not signed in",
        _ => "not installed",
    };

    /// <summary>The agents this computer may use, with the one a plain Start takes marked: for a card, and for one that is not on the board yet (issue 7014).</summary>
    /// <param name="named">The agent a person put on the card, or the one its lost conversation had; null takes the first of the order.</param>
    /// <param name="catalog">The agents Sindri knows.</param>
    /// <param name="checks">Whether an agent can start on this computer.</param>
    /// <param name="picker">The order, and the agents this computer may use.</param>
    /// <param name="cancellationToken">Cancels the checks.</param>
    internal static async ValueTask<Result<IReadOnlyList<CardSeatChoice>>> Offered(string? named, IAgentCatalog catalog, IStartChecks checks, AgentPicker picker, CancellationToken cancellationToken)
    {
        var usable = await picker.Usable([.. _offered.Select(AgentId.From)], cancellationToken).ConfigureAwait(false);
        if (usable.IsError)
        {
            return usable.Error;
        }

        var picked = named is null ? await Plain(usable.Value, picker, cancellationToken).ConfigureAwait(false) : AgentId.From(named);

        // why: the closed list shows the marked line, so the card's own agent has one even when it is not one of the offered
        var offered = picked is not { } own || usable.Value.Contains(own) ? usable.Value : [.. usable.Value, own];
        var choices = new List<CardSeatChoice>(offered.Count);
        foreach (var id in offered)
        {
            choices.Add(new CardSeatChoice(id, AgentOrder.Name(id), id == picked, await Missing(id, catalog, checks, picker, cancellationToken).ConfigureAwait(false)));
        }

        return choices;
    }

    // why: with none that can start the list still marks a line, and that line says what it lacks
    private static async ValueTask<AgentId?> Plain(IReadOnlyList<AgentId> usable, AgentPicker picker, CancellationToken cancellationToken)
    {
        var first = await picker.First(cancellationToken).ConfigureAwait(false);
        return first.IsSuccess ? first.Value.Agent : usable.Count > 0 ? usable[0] : null;
    }

    private static async ValueTask<string?> Missing(AgentId id, IAgentCatalog catalog, IStartChecks checks, AgentPicker picker, CancellationToken cancellationToken)
    {
        var usable = await picker.Usable([id], cancellationToken).ConfigureAwait(false);
        return usable is { IsSuccess: true, Value.Count: 0 }
            ? AgentUse.Outside
            : Lacks(catalog.Resolve(id) is { } agent ? await checks.Agent(agent, cancellationToken).ConfigureAwait(false) : null);
    }
}

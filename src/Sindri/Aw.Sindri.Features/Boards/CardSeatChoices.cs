using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.Boards;

/// <summary>A card's seat with the agents a person can choose for its next Start (issue 6916): which are offered, and why one can't be picked here.</summary>
internal sealed class CardSeatChoices(ICardSeats seats, IAgentCatalog catalog, IStartChecks checks, AgentPicker picker) : ICardSeats
{
    public async ValueTask<Result<CardAgentSeat>> Read(BoardCardDetail card, CancellationToken cancellationToken)
    {
        var read = await seats.Read(card, cancellationToken).ConfigureAwait(false);

        // why: a choice is offered only where the next Start opens a new conversation; a resume keeps its own agent
        if (read.IsError || read.Value is not { Route: "wake", Resumable: false, Occupant: "none", State: "none" or "ended" })
        {
            return read;
        }

        var picked = await CardAgents.Of(card.Card, picker, cancellationToken, forRead: true).ConfigureAwait(false);
        if (picked.IsError)
        {
            return picked.Error;
        }

        var offered = await Offered(picked.Value, catalog, checks, picker, cancellationToken).ConfigureAwait(false);
        return offered.IsError ? offered.Error : read.Value with { Choices = offered.Value };
    }

    /// <summary>Why <paramref name="ready"/> can't start: 'not installed' or 'not signed in'; null when it can.</summary>
    internal static string? Lacks(AgentReadiness? ready) => ready switch
    {
        { Installed: true, SignedIn: true } => null,
        { Installed: true } => "not signed in",
        _ => "not installed",
    };

    /// <summary>The agents this computer may use, with <paramref name="picked"/>, the one a plain Start takes, marked: for a card, and for one that is not on the board yet (issue 7014).</summary>
    internal static async ValueTask<Result<IReadOnlyList<CardSeatChoice>>> Offered(string picked, IAgentCatalog catalog, IStartChecks checks, AgentPicker picker, CancellationToken cancellationToken)
    {
        var usable = await picker.Usable(AgentOrder.Agents, cancellationToken, forRead: true).ConfigureAwait(false);
        if (usable.IsError)
        {
            return usable.Error;
        }

        // why: the closed list shows the marked line, so the card's own agent has one even when it is not one of the offered
        var own = AgentId.From(picked);
        var offered = usable.Value.Contains(own) ? usable.Value : [.. usable.Value, own];
        var choices = new List<CardSeatChoice>(offered.Count);
        foreach (var id in offered)
        {
            var allowed = await picker.Usable([id], cancellationToken, forRead: true).ConfigureAwait(false);
            var ready = catalog.Resolve(id) is { } agent ? await checks.Agent(agent, cancellationToken).ConfigureAwait(false) : null;
            var missing = allowed is { IsSuccess: true, Value.Count: 0 } ? AgentUse.Outside : Lacks(ready);
            choices.Add(new CardSeatChoice(id, CardAgents.Name(id.Value), id == own, missing));
        }

        return choices;
    }
}

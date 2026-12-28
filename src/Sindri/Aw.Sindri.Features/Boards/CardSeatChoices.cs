using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>A card's seat with the agents a person can choose for its next Start (issue 6916): which are offered, and why one can't be picked here.</summary>
internal sealed class CardSeatChoices(ICardSeats seats, IAgentCatalog catalog, IStartChecks checks, AgentPicker picker) : ICardSeats
{
    private static readonly string[] _offered = [CardAgents.Claude, "codex", "antigravity"];

    public async ValueTask<Result<CardAgentSeat>> Read(BoardCardDetail card, CancellationToken cancellationToken)
    {
        var read = await seats.Read(card, cancellationToken).ConfigureAwait(false);

        // why: a choice is offered only where the next Start opens a new conversation; a resume keeps its own agent
        return read.IsError || read.Value is not { Route: "wake", Resumable: false, Occupant: "none", State: "none" or "ended" }
            ? read
            : read.Value with { Choices = await Offered(CardAgents.Of(card.Card), catalog, checks, picker, cancellationToken).ConfigureAwait(false) };
    }

    /// <summary>Why <paramref name="ready"/> can't start: 'not installed' or 'not signed in'; null when it can.</summary>
    internal static string? Lacks(AgentReadiness? ready) => ready switch
    {
        { Installed: true, SignedIn: true } => null,
        { Installed: true } => "not signed in",
        _ => "not installed",
    };

    /// <summary>The agents offered where a plain Start takes <paramref name="picked"/>: for a card, and for one that is not on the board yet (issue 7014).</summary>
    internal static async ValueTask<IReadOnlyList<CardSeatChoice>> Offered(string picked, IAgentCatalog catalog, IStartChecks checks, AgentPicker picker, CancellationToken cancellationToken)
    {
        _ = picker;
        // why: the closed list shows the marked line, so the card's own agent has one even when it is not one of the three
        var offered = _offered.Contains(picked, StringComparer.Ordinal) ? _offered : [.. _offered, picked];
        var choices = new List<CardSeatChoice>(offered.Length);
        foreach (var id in offered)
        {
            var ready = catalog.Resolve(AgentId.From(id)) is { } agent ? await checks.Agent(agent, cancellationToken).ConfigureAwait(false) : null;
            choices.Add(new CardSeatChoice(AgentId.From(id), CardAgents.Name(id), string.Equals(id, picked, StringComparison.Ordinal), Lacks(ready)));
        }

        return choices;
    }
}

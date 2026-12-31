using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What a person does in the "+ Add card" form (<see cref="BoardHubViewModel"/>, continued): open it, add the card, or add it and start its agent.</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>Opens the "+ Add card" form of one column and reads the agents its card can start with.</summary>
    /// <param name="column">The column receiving the new card.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that ends when the agents are listed.</returns>
    internal async Task BeginAddCard(BoardColumnViewModel column, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(column);
        column.BeginAddCard();
        if (_url is not { } url || _board is not { } board)
        {
            return;
        }

        // why: without an answer the form works as it did before the list, and starts the plain agent
        var read = await _api.ListBoardAgents(url, board, cancellationToken).ConfigureAwait(true);
        if (read.IsSuccess)
        {
            column.OfferAgents(read.Value.Agents ?? []);
        }
    }

    /// <summary>Submits the inline "+ Add card" form for one column. It starts nothing; the card keeps the agent picked in the form for its later Start.</summary>
    /// <param name="column">The column receiving the new card.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the card is added.</returns>
    internal async Task SubmitAddCard(BoardColumnViewModel column, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(column);
        var agent = column.NamedAgent;   // before the add, which empties the form
        if (await AddCard(column, cancellationToken).ConfigureAwait(true) is not { } added || agent is null || _url is not { } url)
        {
            return;
        }

        var kept = await _api.SetBoardCardDetails(url, new SetBoardCardDetailsBody(added.Card.Id, Notes: null, Priority: null, Due: null, Labels: null, agent), cancellationToken).ConfigureAwait(true);
        if (kept.IsError)
        {
            column.AddProblem = Labels.BoardAgentNotKept(kept.Error);
        }
    }

    /// <summary>Adds the card of the form and starts its agent, which reads the card.</summary>
    /// <param name="column">The column receiving the new card.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>A task that ends when the start call finishes.</returns>
    internal async Task AddAndStartCard(BoardColumnViewModel column, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(column);
        var agent = column.NamedAgent;   // before the add, which empties the form
        if (await AddCard(column, cancellationToken).ConfigureAwait(true) is not { } added)
        {
            return;
        }

        // why: a newer board read may be on its way, or the board doesn't draw this card, so the answer of the add stands in for it
        var card = _cards.TryGetValue((0, added.Card.Id), out var drawn) ? drawn : Undrawn(added.Card);
        if (agent is not null)
        {
            _agentChoices[added.Card.Id] = agent;   // a refused start is pressed again on the opened card, whose list shows the same agent
        }

        await card.Start(cancellationToken, say: added.Say, agent: agent).ConfigureAwait(true);
    }
}

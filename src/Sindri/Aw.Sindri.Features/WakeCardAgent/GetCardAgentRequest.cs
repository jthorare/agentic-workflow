using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.WakeCardAgent;

/// <summary>Reads a card's seat (GET /sindri/boards/cards/{card}/agent, 'sindri board card agent'); it starts nothing.</summary>
/// <param name="Card">The card's id.</param>
public sealed record GetCardAgentRequest(string Card) : IQuery<CardAgentSeat>;

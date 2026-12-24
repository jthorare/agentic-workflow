using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>One card with its links and history (GET /sindri/board-cards/{card}, 'sindri board card show'; issue 5247): request class.</summary>
/// <param name="Card">The card's id.</param>
public sealed record GetBoardCardRequest(string Card) : IQuery<GetBoardCardResponse>
{
    /// <summary>The exclusive reply cursor for older replies.</summary>
    public long? BeforeSeq { get; init; }

    /// <summary>How many replies, 1 to 100.</summary>
    public int Limit { get; init; } = 25;
}

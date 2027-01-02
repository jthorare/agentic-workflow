namespace Aw.Sindri.Contracts.Boards;

/// <summary>What became of a card agent's question to the home Mate (GET /sindri/mate/asks, GET /sindri/mate/asks/{id}).</summary>
/// <param name="Id">The ask id (UUID v7).</param>
/// <param name="Card">The card id.</param>
/// <param name="Status">'waiting' or 'answered'.</param>
/// <param name="Question">The question text.</param>
/// <param name="AskedBy">Who asked.</param>
/// <param name="AskedAt">When it was asked.</param>
/// <param name="Delivery">How notification to the Mate went.</param>
/// <param name="Answer">The answer text, or null while waiting.</param>
/// <param name="AnsweredBy">Who answered, or null while waiting.</param>
/// <param name="TimedOut">Whether the ask timed out waiting.</param>
public sealed record MateAskView(
    string Id,
    string Card,
    string Status,
    string Question,
    string AskedBy,
    DateTimeOffset AskedAt,
    string Delivery,
    string? Answer = null,
    string? AnsweredBy = null,
    bool TimedOut = false);

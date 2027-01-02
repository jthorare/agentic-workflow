using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>What became of a card agent's question to the home Mate (issue 6109).</summary>
public sealed record MateAskView(
    MateMessageId Id,
    BoardCardId Card,
    string Status,
    string Question,
    string AskedBy,
    DateTimeOffset AskedAt,
    string Delivery,
    string? Answer = null,
    string? AnsweredBy = null,
    bool TimedOut = false);

using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Mate;

/// <summary>What became of a card agent's question to the home Mate (issue 6109).</summary>
internal sealed record MateAskView(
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

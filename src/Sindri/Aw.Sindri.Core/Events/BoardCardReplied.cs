using System.Text.Json.Serialization;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>board.card.replied private ledger payload.</summary>
/// <param name="Card">Card.</param>
/// <param name="ReplyId">ReplyId.</param>
/// <param name="Caller">Caller.</param>
/// <param name="Launch">Launch.</param>
/// <param name="Route">Route.</param>
/// <param name="Target">Target.</param>
/// <param name="RequestSequence">RequestSequence.</param>
/// <param name="Text">Text.</param>
public sealed record BoardCardReplied(BoardCardId Card, BoardReplyId ReplyId, string Caller, string Launch, string Route, string Target, long RequestSequence, string Text)
{
    /// <summary>True when the line was typed and entered, and the screen could not show that the agent took it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Unconfirmed { get; init; }
}

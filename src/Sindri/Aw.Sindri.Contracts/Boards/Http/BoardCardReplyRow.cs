using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>One confirmed reply with scrubbed text.</summary>
/// <param name="Card">Card.</param>
/// <param name="ReplyId">ReplyId.</param>
/// <param name="Caller">Caller.</param>
/// <param name="Launch">Launch.</param>
/// <param name="Route">Route.</param>
/// <param name="Target">Target.</param>
/// <param name="Sequence">Sequence.</param>
/// <param name="At">At.</param>
/// <param name="Text">Text.</param>
public sealed record BoardCardReplyRow(
    BoardCardId Card,
    BoardReplyId ReplyId,
    string Caller,
    string Launch,
    string Route,
    string Target,
    long Sequence,
    DateTimeOffset At,
    string Text);

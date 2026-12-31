using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>What became of a send.</summary>
/// <param name="ReplyId">The reply id.</param>
/// <param name="Outcome">'delivered', 'sent' (typed, not provably taken), 'uncertain' or 'released'.</param>
/// <param name="Note">With the outcome 'queued', a sentence for the person.</param>
public sealed record ReplyToCardResponse(
    BoardReplyId ReplyId,
    string Outcome,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Note = null)
{
    /// <summary>The agent whose terminal got the text, as the card's session link names it; null when the send was not typed now (issue 6393).</summary>
    public string? To { get; init; }
}

using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>What became of a send.</summary>
/// <param name="ReplyId">The reply id.</param>
/// <param name="Outcome">'delivered', 'sent' (typed, not provably taken), 'uncertain' or 'released'.</param>
public sealed record ReplyToCardResponse(BoardReplyId ReplyId, string Outcome)
{
    /// <summary>The agent whose terminal got the text, as the card's session link names it; null when the send was not typed now (issue 6393).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? To { get; init; }
}

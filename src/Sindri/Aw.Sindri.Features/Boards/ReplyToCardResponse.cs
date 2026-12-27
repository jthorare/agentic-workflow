using System.Text.Json.Serialization;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>What became of a send.</summary>
/// <param name="ReplyId">The reply id.</param>
/// <param name="Outcome">'delivered', 'sent' (typed, not provably taken), 'uncertain' or 'released'.</param>
/// <param name="Note">With the outcome 'queued', a sentence for the person.</param>
public sealed record ReplyToCardResponse(BoardReplyId ReplyId, string Outcome, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Note = null);

namespace Aw.Sindri.Features.Boards;

/// <summary>What became of a send.</summary>
/// <param name="ReplyId">The reply id.</param>
/// <param name="Outcome">'delivered', 'uncertain' or 'released'.</param>
public sealed record ReplyToCardResponse(string ReplyId, string Outcome);

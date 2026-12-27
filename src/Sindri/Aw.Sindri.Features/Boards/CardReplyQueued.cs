namespace Aw.Sindri.Features.Boards;

/// <summary>What the queue did with a reply: its answer, or nothing and the reply goes now, with what to say about that.</summary>
internal sealed record CardReplyQueued(ReplyToCardResponse? Answer, string? Note);

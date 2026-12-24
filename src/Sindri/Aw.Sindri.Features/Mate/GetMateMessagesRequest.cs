using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Mate;

/// <summary>What the owner and the Mate said to each other (GET /sindri/mate/messages, issue 5668).</summary>
/// <param name="After">The place of the last message the caller has; null for the newest messages.</param>
/// <param name="Conversation">The conversation <paramref name="After"/> belongs to; in another one the newest messages are the answer.</param>
internal sealed record GetMateMessagesRequest(long? After = null, string? Conversation = null) : IQuery<GetMateMessagesResponse>;

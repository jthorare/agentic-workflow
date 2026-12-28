using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.SessionChat;

/// <summary>What the owner and one agent session said to each other (GET /sindri/sessions/{provider}/{id}/messages, issue 7040).</summary>
/// <param name="Ref">The session.</param>
/// <param name="After">The place of the last message the caller has; null for the newest messages.</param>
/// <param name="Conversation">The conversation <paramref name="After"/> belongs to; in another one the newest messages are the answer.</param>
/// <param name="Before">A place from an earlier answer, to read the messages before it; needs <paramref name="Conversation"/> and excludes <paramref name="After"/>.</param>
internal sealed record GetSessionMessagesRequest(SessionRef Ref, long? After = null, string? Conversation = null, long? Before = null) : IQuery<GetSessionMessagesResponse>;

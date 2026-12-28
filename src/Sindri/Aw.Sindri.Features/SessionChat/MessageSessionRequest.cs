using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.SessionChat;

/// <summary>Types one message into an agent session's terminal, at most once (POST /sindri/sessions/{provider}/{id}/messages, issue 7040).</summary>
/// <param name="Ref">The session.</param>
/// <param name="Message">The sender's id: a lower-case UUID version 7. A repeat of it never types again.</param>
/// <param name="Text">One line, 1 to 4000 characters.</param>
/// <param name="Conversation">The conversation the text was written for.</param>
internal sealed record MessageSessionRequest(SessionRef Ref, string Message, string Text, string Conversation) : ICommand<MessageSessionResponse>;

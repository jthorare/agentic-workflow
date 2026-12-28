using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Mate;

/// <summary>Types one message into the Mate's terminal, at most once (POST /sindri/mate/messages, issue 5668).</summary>
/// <param name="Message">The sender's id: a lower-case UUID version 7. A repeat of it never types again.</param>
/// <param name="Text">One line, 1 to 4000 characters.</param>
/// <param name="Conversation">The conversation the text was written for.</param>
internal sealed record MessageMateRequest(string Message, string Text, string Conversation) : ICommand<MessageMateResponse>;

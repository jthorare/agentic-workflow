using Aw.Kernel;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.Chat;

namespace Aw.Sindri.Features.SessionChat;

/// <summary>Who may use the chat with a session (issue 7040): see <see cref="ChatOwner"/>.</summary>
internal static class SessionChatCaller
{
    /// <summary>SND-AUTH-002 for everyone but the owner.</summary>
    /// <param name="callers">The caller of the code running now.</param>
    /// <returns>The refusal, or null for the owner.</returns>
    internal static Error? Refusal(ICallerContextAccessor callers) =>
        ChatOwner.Refusal(callers, "the chat with an agent is for the owner, at this computer or on a paired device");
}

using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Chat;

/// <summary>
/// Who may use a chat with an agent (issues 5668, 7040): the owner, at the computer or on a paired device. The authorization table gives agent sessions the owner's commands,
/// so this check stands in the services: an agent must not read what the owner says to an agent, nor speak as the owner. The Mate itself is refused too.
/// </summary>
internal static class ChatOwner
{
    /// <summary>SND-AUTH-002 for everyone but the owner.</summary>
    /// <param name="callers">The caller of the code running now.</param>
    /// <param name="refusal">What the refusal says.</param>
    /// <returns>The refusal, or null for the owner.</returns>
    internal static Error? Refusal(ICallerContextAccessor callers, string refusal) => callers.Current switch
    {
        { IsMate: true } => SindriErrors.AuthRefused.With(refusal),
        { Class: CallerClass.Human } => null,
        { Class: CallerClass.RemoteHuman, RemoteDevice: not null } => null,
        _ => SindriErrors.AuthRefused.With(refusal),
    };
}

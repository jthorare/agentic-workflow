using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Mate;

/// <summary>
/// Who may use the chat with the Mate (issue 5668): the owner, at the computer or on a paired device. The authorization table gives agent sessions the owner's commands,
/// so this check stands in both services: an agent must not read what the owner says to the Mate, nor speak as the owner. The Mate itself is refused too.
/// </summary>
internal static class MateChatCaller
{
    /// <summary>SND-AUTH-002 for everyone but the owner.</summary>
    /// <param name="callers">The caller of the code running now.</param>
    /// <returns>The refusal, or null for the owner.</returns>
    internal static Error? Refusal(ICallerContextAccessor callers) => callers.Current switch
    {
        { IsMate: true } => Refused(),
        { Class: CallerClass.Human } => null,
        { Class: CallerClass.RemoteHuman, RemoteDevice: not null } => null,
        _ => Refused(),
    };

    private static Error Refused() => SindriErrors.AuthRefused.With("the chat with the Mate is for the owner, at this computer or on a paired device");
}

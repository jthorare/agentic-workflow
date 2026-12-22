using Aw.Kernel;

namespace Aw.Sindri.Core.Commands;

/// <summary>
/// The check for a command a person or an agent session may run: agent sessions act with the owner's authority, and the attribution on <see cref="CallerContext.Actor"/> says which session did it.
/// Only Sindri's own services, and a call with no caller, are refused.
/// </summary>
public static class OwnerCaller
{
    /// <summary>SND-AUTH-002 when <paramref name="callers"/>' caller is not a person or an agent session.</summary>
    /// <param name="callers">The caller of the code running now.</param>
    /// <param name="what">The command, in words ("restarting Sindri").</param>
    /// <returns>The refusal, or null for a person or a session.</returns>
    public static Error? Refusal(ICallerContextAccessor callers, string what) =>
        callers.Current is { Class: CallerClass.Human or CallerClass.Session } or { IsMate: true }
            ? null
            : SindriErrors.AuthRefused.With($"{what} is for a person or an agent session");

    /// <summary>
    /// The same as <see cref="Refusal"/>, plus the owner on a paired device (boards PR 13, D10). Only for a command that <see cref="Remote.RemoteScope"/> lists:
    /// the authorization table has already refused a paired device every other command.
    /// </summary>
    /// <param name="callers">The caller of the code running now.</param>
    /// <param name="what">The command, in words ("moving a card").</param>
    /// <returns>The refusal, or null for a person, at the keyboard or on a paired device, and for a session.</returns>
    public static Error? RefusalUnlessPaired(ICallerContextAccessor callers, string what) =>
        callers.Current is { Class: CallerClass.RemoteHuman }
            ? null
            : Refusal(callers, what);   // the same words: a caller reads one refusal whichever check it met

    /// <summary>
    /// SND-AUTH-002 unless the caller is the person at the keyboard. For what opens this machine to another device (minting a pair code, remote on; REQ-13): an agent session and the Mate are refused,
    /// though <see cref="Refusal"/> lets them run other commands, the ones that close it (remote off, revoke) included. It reads the caller's class, so it stops a session that calls as itself; it is no barrier against a
    /// session that runs outside the sandbox and reads the person's token.
    /// </summary>
    /// <param name="callers">The caller of the code running now.</param>
    /// <param name="what">The command, in words ("minting a pair code").</param>
    /// <returns>The refusal, or null for the person at the keyboard.</returns>
    public static Error? RefusalUnlessKeyboard(ICallerContextAccessor callers, string what) =>
        callers.Current is { Class: CallerClass.Human, IsMate: false }
            ? null
            : SindriErrors.AuthRefused.With($"{what} is for the person at the keyboard (fix: run it from your own terminal or the app)");
}

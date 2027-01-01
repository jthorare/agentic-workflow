using Aw.Kernel;

namespace Aw.Sindri.Core.Commands;

/// <summary>
/// The check for a command a person or an agent session may run: agent sessions act with the owner's authority, and the attribution on <see cref="CallerContext.Actor"/> says which session did it.
/// Only Sindri's own services, and a call with no caller, are refused.
/// </summary>
public static class OwnerCaller
{
    /// <summary>Whether the caller is a person: the owner at this computer (not the home Mate) or a paired device.</summary>
    /// <param name="caller">The caller.</param>
    /// <returns>True for a person.</returns>
    public static bool IsPerson(CallerContext caller) =>
        caller is { Class: CallerClass.Human, IsMate: false } or { Class: CallerClass.RemoteHuman, RemoteDevice: not null };

    /// <summary>SND-AUTH-002 when <paramref name="callers"/>' caller is not a person or an agent session.</summary>
    /// <param name="callers">The caller of the code running now.</param>
    /// <param name="what">The command, in words ("restarting Sindri").</param>
    /// <returns>The refusal, or null for a person or a session.</returns>
    public static Error? Refusal(ICallerContextAccessor callers, string what) =>
        callers.Current is { Class: CallerClass.Human or CallerClass.Session } or { IsMate: true }
            ? null
            : SindriErrors.AuthRefused.With($"{what} is for a person or an agent session");

    /// <summary>SND-AUTH-002 unless the caller is the owner in person: no agent session, no home Mate, no paired device.</summary>
    /// <param name="callers">The caller of the code running now.</param>
    /// <param name="what">The command, in words ("changing a merge permission").</param>
    /// <returns>The refusal, or null for the owner.</returns>
    public static Error? RefusalUnlessOwner(ICallerContextAccessor callers, string what) =>
        callers.Current is { Class: CallerClass.Human, IsMate: false }
            ? null
            : SindriErrors.AuthRefused.With($"Only the owner may do this: {what}");

    /// <summary>SND-AUTH-002 unless the caller is a person: the owner at this computer or on a paired device (no agent session, no home Mate).</summary>
    /// <param name="callers">The caller of the code running now.</param>
    /// <param name="what">The command, in words ("changing the standing instructions").</param>
    /// <returns>The refusal, or null for a person.</returns>
    public static Error? RefusalUnlessPerson(ICallerContextAccessor callers, string what) =>
        callers.Current is { } caller && IsPerson(caller)
            ? null
            : SindriErrors.AuthRefused.With($"Only the owner may do this: {what}");

    /// <summary>SND-AUTH-002 unless the caller is a person pressing in the app (not a terminal, session, or home Mate).</summary>
    /// <param name="callers">The caller of the code running now.</param>
    /// <param name="what">The command, in words ("submitting a pull request review").</param>
    /// <returns>The refusal, or null for an app person.</returns>
    public static Error? RefusalUnlessAppPerson(ICallerContextAccessor callers, string what) =>
        RefusalUnlessPerson(callers, what)
        ?? (callers.Current is { Terminal: true } ? SindriErrors.AuthRefused.With(what + " is for a press in the app") : null);

    /// <summary>
    /// The same as <see cref="Refusal"/>, plus the owner on a paired device (boards PR 13, D10). Only for a command that <see cref="Remote.RemoteScope"/> lists:
    /// the authorization table has already refused a paired device every other command.
    /// </summary>
    /// <param name="callers">The caller of the code running now.</param>
    /// <param name="what">The command, in words ("moving a card").</param>
    /// <returns>The refusal, or null for a person, at the keyboard or on a paired device, and for a session.</returns>
    public static Error? RefusalUnlessPaired(ICallerContextAccessor callers, string what) =>
        callers.Current is { Class: CallerClass.RemoteHuman, RemoteDevice: not null }
            ? null
            : Refusal(callers, what);   // the same words: a caller reads one refusal whichever check it met
}

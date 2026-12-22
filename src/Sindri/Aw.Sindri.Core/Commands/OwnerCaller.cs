using Aw.Kernel;

namespace Aw.Sindri.Core.Commands;

/// <summary>
/// The check for a command that is the owner's (first-run spec decisions 11, 13 and 29): the caller must have shown the per-start human token, which makes it the <see cref="CallerClass.Human"/> class, as
/// `sindri profile set` requires (Host/Commands/Verbs.cs SetProfileKey), or be the verified Centralized Mate (<see cref="CallerContext.IsMate"/>). Ordinary sessions Sindri launched are refused: they carry a launch
/// secret without Mate verification, so the host makes them a session whatever token they send (Host/CallerContextMiddleware.cs AsLaunched). An agent the owner started in their own terminal can read the token,
/// so it counts as the owner. The guard is against honest mistakes, not a hostile agent.
/// </summary>
public static class OwnerCaller
{
    /// <summary>SND-AUTH-002 when <paramref name="callers"/>' caller is not the owner or the verified Centralized Mate.</summary>
    /// <param name="callers">The caller of the code running now.</param>
    /// <param name="what">The command, in words ("restarting Sindri").</param>
    /// <returns>The refusal, or null for the owner or Mate.</returns>
    public static Error? Refusal(ICallerContextAccessor callers, string what) =>
        callers.Current is { Class: CallerClass.Human } or { IsMate: true }
            ? null
            : SindriErrors.AuthRefused.With($"{what} is for the person at the keyboard (fix: run it from your own terminal or the app)");

    /// <summary>
    /// SND-AUTH-002 unless the caller is the owner at the keyboard or the owner on a paired device (boards PR 13, D10). Only for a command that
    /// <see cref="Remote.RemoteScope"/> lists: the authorization table has already refused a paired device every other command.
    /// </summary>
    /// <param name="callers">The caller of the code running now.</param>
    /// <param name="what">The command, in words ("moving a card").</param>
    /// <returns>The refusal, or null for the owner, at the keyboard or on a paired device.</returns>
    public static Error? RefusalUnlessPaired(ICallerContextAccessor callers, string what) =>
        callers.Current is { Class: CallerClass.Human or CallerClass.RemoteHuman }
            ? null
            : Refusal(callers, what);   // the same words: a session reads one refusal whichever check it met
}

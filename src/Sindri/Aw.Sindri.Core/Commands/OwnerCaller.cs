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
}

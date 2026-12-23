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
}

using Aw.Kernel;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Core.Memory;

/// <summary>
/// The memories only the owner writes (Boards PR 7, R5-07): 'standing-instructions' and 'router-corrections' steer the inbox triage and the router, so a launched session, a workflow node or the host
/// must not create them, add a fact or forget one. The rule sits here in Core so the three memory slices share it without calling each other (ARCH-SLICE-001).
/// Only <see cref="CallerClass.Human"/> passes: a workflow's 'memory_write' node runs as 'service:workflow', and a session can author a workflow, so a service caller is refused too.
/// </summary>
public static class ReservedMemoryNames
{
    /// <summary>The owner's standing instructions to the triage mate.</summary>
    public const string StandingInstructions = "standing-instructions";

    /// <summary>The owner's corrections to the router's choices.</summary>
    public const string RouterCorrections = "router-corrections";

    /// <summary>Whether <paramref name="name"/> is one of the owner-only memories.</summary>
    /// <param name="name">The memory's name.</param>
    /// <returns>True for a reserved name.</returns>
    public static bool IsReserved(MemoryName name) =>
        string.Equals(name.Value, StandingInstructions, StringComparison.Ordinal) || string.Equals(name.Value, RouterCorrections, StringComparison.Ordinal);

    /// <summary>The refusal for a caller that may not change <paramref name="name"/>.</summary>
    /// <param name="callers">The caller of the code running now.</param>
    /// <param name="name">The memory's name.</param>
    /// <returns>SND-AUTH-002 for a reserved name and a caller that is not the owner; null otherwise.</returns>
    public static Error? Refusal(ICallerContextAccessor callers, MemoryName name)
    {
        ArgumentNullException.ThrowIfNull(callers);
        return IsReserved(name) ? OwnerCaller.Refusal(callers, $"changing the '{name.Value}' memory") : null;
    }
}

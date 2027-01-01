using Aw.Kernel;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Core.Memory;

/// <summary>
/// The memories only a person or an agent session writes (Boards PR 7, R5-07): 'standing-instructions' and 'router-corrections' steer the inbox triage and the router, so a workflow node or the host
/// must not create them, add a fact or forget one. The rule sits here in Core so the three memory slices share it without calling each other (ARCH-SLICE-001).
/// <see cref="OwnerCaller"/> decides: a workflow's 'memory_write' node runs as 'service:workflow', so it is refused.
/// </summary>
public static class ReservedMemoryNames
{
    /// <summary>The owner's standing instructions to the triage mate.</summary>
    public const string StandingInstructions = "standing-instructions";

    /// <summary>The owner's corrections to the router's choices.</summary>
    public const string RouterCorrections = "router-corrections";

    /// <summary>The empirical research memory: only the owner in person or a workflow run (<c lang="text">service:workflow</c>) may write or forget facts in it.</summary>
    public const string EmpiricalResearch = "empirical-research";

    /// <summary>The strategic evolution cooldowns, with the same writers as <see cref="EmpiricalResearch"/>: a session that could write here could hide a theme for 14 days.</summary>
    public const string StrategicEvolution = "strategic-evolution";

    private const string WorkflowActor = "service:workflow";

    /// <summary>Whether <paramref name="name"/> is one of the reserved memories.</summary>
    /// <param name="name">The memory's name.</param>
    /// <returns>True for a reserved name.</returns>
    public static bool IsReserved(MemoryName name) =>
        string.Equals(name.Value, StandingInstructions, StringComparison.Ordinal) || string.Equals(name.Value, RouterCorrections, StringComparison.Ordinal);

    /// <summary>Whether <paramref name="name"/> is a static workflow/owner-only memory.</summary>
    /// <param name="name">The memory's name.</param>
    /// <returns>True for a workflow/owner-only memory.</returns>
    public static bool IsWorkflowOwned(MemoryName name) =>
        string.Equals(name.Value, EmpiricalResearch, StringComparison.Ordinal) || string.Equals(name.Value, StrategicEvolution, StringComparison.Ordinal);

    /// <summary>Whether <paramref name="caller"/> is a person or a workflow run (<c lang="text">service:workflow</c>).</summary>
    /// <param name="caller">The caller, or null.</param>
    /// <returns>True for a person or a workflow run.</returns>
    public static bool IsOwnerOrWorkflow(CallerContext? caller) =>
        caller is not null
        && (OwnerCaller.IsPerson(caller)
            || (caller.Class == CallerClass.Service && string.Equals(caller.Actor, WorkflowActor, StringComparison.Ordinal)));

    /// <summary>The refusal for a caller that may not change <paramref name="name"/>.</summary>
    /// <param name="callers">The caller of the code running now.</param>
    /// <param name="name">The memory's name.</param>
    /// <returns>SND-AUTH-002 for a reserved name and a caller that is not a person or an agent session; null otherwise.</returns>
    public static Error? Refusal(ICallerContextAccessor callers, MemoryName name)
    {
        ArgumentNullException.ThrowIfNull(callers);
        return IsReserved(name) ? OwnerCaller.Refusal(callers, $"changing the '{name.Value}' memory") : null;
    }

    /// <summary>The refusal for a caller that may not write or forget in a workflow/owner-only memory.</summary>
    /// <param name="callers">The caller of the code running now.</param>
    /// <param name="name">The memory's name.</param>
    /// <returns>SND-AUTH-002 unless the caller is a person or <c lang="text">service:workflow</c>; null otherwise.</returns>
    public static Error? WorkflowOwnedRefusal(ICallerContextAccessor callers, MemoryName name)
    {
        ArgumentNullException.ThrowIfNull(callers);
        return IsOwnerOrWorkflow(callers.Current)
            ? null
            : SindriErrors.AuthRefused.With($"changing the '{name.Value}' memory is for the owner or a workflow only");
    }
}

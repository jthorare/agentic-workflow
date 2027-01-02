using Aw.Kernel;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Core.Commands;

/// <summary>
/// Whose yes lets a high-risk command run: the owner's, at the keyboard or on a paired device, or an agent session's (it acts with the owner's authority). Two places ask. Both routes that answer a question ask before they store the answer, so a refusal leaves the question open.
/// The 'command_gate' block asks again before the command runs. Both read <see cref="PairedDevicesCount"/>, so a stored yes is never refused later for who gave it. A service and a caller on the
/// remote port with no paired device never count.
/// </summary>
public static class OwnerApproval
{
    /// <summary>Gets a value indicating whether a yes from a paired device counts. This is the one switch: with false, only the person at the keyboard approves.</summary>
    internal static bool PairedDevicesCount => true;

    /// <summary>Gets what an approving actor starts with, for a workflow's code node, which is compiled on its own and can't call this class.</summary>
    internal static IReadOnlyList<string> ActorPrefixes => PairedDevicesCount ? [CallerContext.HumanPrefix, CallerContext.RemoteDevicePrefix] : [CallerContext.HumanPrefix];

    /// <summary>Why the caller may not say yes to a high-risk command, or null when it may.</summary>
    /// <param name="callers">The caller of the code running now.</param>
    /// <param name="what">The command, in words ("answering a high-risk question").</param>
    /// <returns>SND-AUTH-002, or null for the owner.</returns>
    public static Error? Refusal(ICallerContextAccessor callers, string what)
    {
        ArgumentNullException.ThrowIfNull(callers);
        return PairedDevicesCount && callers.Current is { Class: CallerClass.RemoteHuman, RemoteDevice: not null } ? null : OwnerCaller.Refusal(callers, what);
    }

    /// <summary>Whether a recorded answer was given by the person at the keyboard ('human:…').</summary>
    /// <param name="actor">The actor the answer carries.</param>
    /// <returns>True for the person at the keyboard.</returns>
    internal static bool AtKeyboard(string actor) => actor.StartsWith(CallerContext.HumanPrefix, StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(actor[CallerContext.HumanPrefix.Length..]);

    /// <summary>Whether this actor is the owner at this computer, for what no agent may decide: a 'human:' actor that isn't the Mate.</summary>
    /// <param name="actor">The actor as the ledger keeps it.</param>
    /// <returns>True for the owner.</returns>
    public static bool IsOwner(string? actor) =>
        actor is not null && AtKeyboard(actor) && !string.Equals(actor, CallerContext.MateActor, StringComparison.Ordinal);

    /// <summary>The paired device that gave a recorded answer ('remote:dev_…').</summary>
    /// <param name="actor">The actor the answer carries.</param>
    /// <returns>The device, or null when no paired device gave it or a paired device's yes doesn't count.</returns>
    internal static DeviceId? DeviceOf(string actor) =>
        PairedDevicesCount && actor.StartsWith(CallerContext.RemoteDevicePrefix, StringComparison.Ordinal) && DeviceId.TryFrom(actor[CallerContext.RemotePrefix.Length..], out var device) ? device : null;
}

using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Why this phone's key isn't known to be gone from a computer, and what to do about it.</summary>
internal static class KeyRemovalText
{
    internal const string Stopped = "It was stopped before the computer answered. Try again.";

    /// <summary>Reads the end of a removal.</summary>
    /// <param name="computer">Which computer.</param>
    /// <param name="state">Where the link ended.</param>
    /// <returns>Null when the line is gone, which only an idle link says.</returns>
    internal static string? WhyNot(Computer computer, LinkState state) => state switch
    {
        { Phase: LinkPhase.Idle } => null,
        { HostKey.IsChanged: true } or { Failure: LinkFailure.HostKeyChanged } =>
            $"{computer.Name} shows another fingerprint than the one this phone trusted, so the phone didn't sign in. Connect to it first and compare the fingerprints.",
        { HostKey: not null } => $"This phone hasn't trusted {computer.Name}'s fingerprint yet, so it didn't sign in. Connect to it first and compare the fingerprint.",
        { Failure: LinkFailure.Unreachable } => "It didn't answer. Wake it, check that the phone can reach its network, then try again.",
        { Failure: LinkFailure.ConnectionRefused } => "It refused the connection. Turn on Remote Login on a Mac, or start sshd on Linux, then try again.",
        { Failure: LinkFailure.KeyRejected } => "It doesn't take this phone's key any more, so the phone can't sign in to look for the line.",
        { Detail: { Length: > 0 } detail } => $"{char.ToUpperInvariant(detail[0])}{detail[1..].TrimEnd('.')}. Try again.",
        _ => "The computer gave no reason. Try again.",
    };
}

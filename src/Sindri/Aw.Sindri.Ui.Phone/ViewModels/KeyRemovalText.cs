using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Why this phone's key isn't known to be gone from a computer, and what to do about it.</summary>
internal static class KeyRemovalText
{
    internal const string Stopped = "It was stopped before the computer answered. Try again.";

    /// <summary>The phone couldn't write something while it took the key off.</summary>
    internal const string NotSaved = "This phone couldn't save, so the key may still be on the computer. Free some space and try again.";

    /// <summary>The screen while the key is taken off a computer that answers under a saved one's name.</summary>
    /// <param name="computer">The saved computer.</param>
    /// <returns>The screen.</returns>
    internal static FailureCard Working(Computer computer) => new(
        PhoneTone.Primary, "…", "Taking this phone's key off", [$"Signing in to the computer that answers as {computer.Name}."], [new("Stop", FailureAction.DontConnect)]);

    /// <summary>The screen after that computer said that the key is gone.</summary>
    /// <param name="computer">The saved computer.</param>
    /// <returns>The screen.</returns>
    internal static FailureCard OffOther(Computer computer) => new(
        PhoneTone.Primary,
        "✓",
        "This phone's key is off that computer",
        [$"{computer.Name} stays in your list. The one this phone knew may still have this phone's key."],
        [new("Done", FailureAction.DontConnect)]);

    /// <summary>The screen when that computer didn't say so.</summary>
    /// <param name="computer">The saved computer.</param>
    /// <param name="why">Why it isn't known.</param>
    /// <returns>The screen.</returns>
    internal static FailureCard MaybeOnOther(Computer computer, string why) => new(
        PhoneTone.Warning,
        "!",
        "This phone's key may still be on that computer",
        [why, PhoneLabels.ByHand(computer)],
        [new("Try again", FailureAction.RemoveKey), new("Done", FailureAction.DontConnect, ButtonLook.Plain)]);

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
        { KeyUnusable: true } => "This phone couldn't use its key, so it didn't sign in. Unlock the phone and try again.",
        { Detail: { Length: > 0 } detail } => Said(computer, FailureText.WithoutHome(detail)),
        _ => "The computer gave no reason. Try again.",
    };

    private static string Said(Computer computer, string line) => FailureText.NamesAddress(line, computer.Host)
        ? "It didn't say that the key is gone. Try again."
        : $"{char.ToUpperInvariant(line[0])}{line[1..].TrimEnd('.')}. Try again.";
}

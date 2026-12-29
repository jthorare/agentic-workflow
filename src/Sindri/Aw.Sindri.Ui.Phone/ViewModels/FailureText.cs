using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The words of every failure: what happened, what to do, one next step.</summary>
internal static partial class FailureText
{
    private const string Stop = "!";
    private const string LocalNetwork = "If it is awake, iPhone may be keeping Sindri off your network. Turn on Sindri in Settings › Privacy & Security › Local Network.";

    private static readonly FailureButton _again = new("Try again", FailureAction.TryAgain);

    private static readonly Dictionary<LinkFailure, string> _short = new()
    {
        [LinkFailure.WrongPassword] = "wrong password",
        [LinkFailure.PasswordsNotAllowed] = "takes keys only",
        [LinkFailure.KeyRejected] = "doesn't know this phone",
        [LinkFailure.KeyRejectedAfterInstall] = "refuses this phone's key",
        [LinkFailure.ConnectionRefused] = "refused the connection",
        [LinkFailure.Unreachable] = "asleep or off",
        [LinkFailure.SindriNotInstalled] = "Sindri isn't installed",
        [LinkFailure.SindriNotRunning] = "Sindri isn't running",
        [LinkFailure.RemoteOff] = "remote access is off",
        [LinkFailure.PortClosed] = "its remote port is closed",
        [LinkFailure.HostKeyChanged] = "its fingerprint changed",
        [LinkFailure.ComputerChanged] = "another computer answers",
        [LinkFailure.AccessEnded] = "access ended",
        [LinkFailure.ConnectionLost] = "connection lost",
        [LinkFailure.ForwardingRefused] = "ssh allows no tunnels",
        [LinkFailure.KnownHostsRefused] = "ssh doesn't trust its key",
        [LinkFailure.SavedIdentityUnreadable] = "saved identity can't be read",
        [LinkFailure.SindriDataUnreadable] = "can't reach its data",
        [LinkFailure.Cancelled] = "stopped",
        [LinkFailure.Other] = "something went wrong",
        [LinkFailure.SindriStarting] = "still starting",
    };

    private static readonly Dictionary<PasswordTrace, string> _traces = new()
    {
        [PasswordTrace.None] = "This phone didn't pair with it. No password was sent.",
        [PasswordTrace.MaybeSent] =
            "This phone didn't pair with it. That computer may have got your password, and this phone's key may have been added to it. If it isn't yours, change the password you typed.",
        [PasswordTrace.Sent] =
            "This phone didn't pair with it. That computer did get your password, and this phone's key was added to it. If it isn't yours, change the password you typed.",
    };

    private static readonly Dictionary<LinkFailure, Func<Computer, FailureCard>> _cards = new()
    {
        [LinkFailure.WrongPassword] = static c => Card(
            PhoneTone.Error, "That password didn't work", $"{c.Name} didn't accept the password for {c.User}. Check the user name too.", new("Enter it again", FailureAction.EnterPassword)),
        [LinkFailure.PasswordsNotAllowed] = static c => Card(
            PhoneTone.Warning, $"{c.Name} only takes keys", "It doesn't accept passwords over ssh. Add this phone's key by hand instead.", new("Use a key", FailureAction.UseKey)),
        [LinkFailure.KeyRejected] = static c => Card(
            PhoneTone.Warning, $"{c.Name} no longer knows this phone", "The phone's key was removed from the computer. Enter the computer's password once to add it again.", new("Enter password", FailureAction.EnterPassword)),
        [LinkFailure.KeyRejectedAfterInstall] = static c => Card(
            PhoneTone.Warning, $"{c.Name} has this phone's key but refuses it", $"Check on the computer that ssh allows key sign-in for {c.User} and that ~/.ssh is only yours to write.", _again),
        [LinkFailure.ConnectionRefused] = static c => Card(
            PhoneTone.Warning, $"{c.Name} refused the connection", "Remote Login is probably off. On the Mac: System Settings › General › Sharing › Remote Login, turn it on. On Linux: start sshd.", _again),
        [LinkFailure.Unreachable] = static c => Card(
            PhoneTone.Warning, $"Can't reach {c.Name}", "It is asleep, off, or on another network. Wake it or open its lid.", _again, "z"),
        [LinkFailure.SindriNotInstalled] = static c => new FailureCard(
            PhoneTone.Warning, "?", $"Sindri isn't installed on {c.Name}", ["Signed in fine, but there is no sindri there. Install it on the computer, then try again."], [new("Copy install steps", FailureAction.CopyInstallSteps, ButtonLook.Plain), _again]),
        [LinkFailure.SindriNotRunning] = static c => Card(
            PhoneTone.Primary, $"Sindri isn't running on {c.Name}", "Start it from here, or open the Sindri app on the computer.", new("Start Sindri", FailureAction.StartSindri), "S"),
        [LinkFailure.SindriStarting] = static c => Card(
            PhoneTone.Primary, $"{c.Name} is still starting", "Try again in a moment.", _again, "S"),
        [LinkFailure.RemoteOff] = static c => Card(
            PhoneTone.Warning, $"Remote access is off on {c.Name}", "Turn it on in Sindri's Settings on the computer.", _again),
        [LinkFailure.PortClosed] = static c => new FailureCard(
            PhoneTone.Warning,
            Stop,
            $"{c.Name}'s remote port is closed",
            ["Sindri runs there, but the phone can't get in. Often another program is using its port.", "On the computer, run 'sindri remote status'. It says why and what to do. Then try again."],
            [_again]),
        [LinkFailure.HostKeyChanged] = static c => Card(
            PhoneTone.Error, $"{c.Name}'s fingerprint changed", "This phone stopped before it signed in. This happens after a reinstall. It can also mean another machine is answering for it.", new("Compare fingerprints", FailureAction.CompareFingerprints)),
        [LinkFailure.ComputerChanged] = static c => new FailureCard(
            PhoneTone.Error,
            Stop,
            $"This isn't the {c.Name} this phone knows",
            ["Another Sindri install answers under this name. Either Sindri was reinstalled on your computer, or another computer is answering for it."],
            [new("Don't connect", FailureAction.DontConnect), new("It's a new install: use it", FailureAction.UseNewInstall, ButtonLook.Quiet)]),
        [LinkFailure.AccessEnded] = static c => Card(
            PhoneTone.Warning, "This phone's access ended", $"{c.Name} no longer accepts this phone. Pair it again to keep going. Your ssh sign-in still works.", new("Pair again", FailureAction.PairAgain)),
        // Only the computer's ssh program says this, never a phone; the screen exists so that every failure has one.
        [LinkFailure.KnownHostsRefused] = static c => new FailureCard(
            PhoneTone.Warning,
            Stop,
            $"ssh doesn't trust {c.Name}'s key",
            ["Connect to it once in a terminal, check the fingerprint there, then try again."],
            [_again]),
        [LinkFailure.SavedIdentityUnreadable] = static c => Card(
            PhoneTone.Error, $"Can't read the saved identity of {c.Name}", "This phone can't compare fingerprints, so it didn't connect. Check the fingerprint on the computer, then pair again.", new("Check the fingerprint and pair again", FailureAction.CheckAgain)),
        [LinkFailure.SindriDataUnreadable] = static c => Card(
            PhoneTone.Warning, "Can't reach Sindri's data. Try again.", $"Sindri on {c.Name} answered, but it couldn't read its own data. This phone is still paired.", _again),
        [LinkFailure.ForwardingRefused] = static c => new FailureCard(
            PhoneTone.Warning,
            Stop,
            $"ssh on {c.Name} doesn't allow tunnels",
            ["Sign-in worked, but the computer refused the tunnel. It may be restarting: try again in a minute.", "If it stays, set the line below in /etc/ssh/sshd_config on the computer and restart ssh."],
            [_again],
            "AllowTcpForwarding yes"),
    };

    /// <summary>Gives the screen of a failure.</summary>
    /// <param name="failure">Why the link failed.</param>
    /// <param name="computer">Which computer.</param>
    /// <param name="detail">The link's own line, or null. Shown only where the failure has no words of its own, and never when it names an address.</param>
    /// <param name="asksForLocalNetwork">True when the phone lets an app on the local network only after the person said yes.</param>
    /// <param name="sent">What is known about a password that went to the computer that answers.</param>
    /// <returns>The screen.</returns>
    internal static FailureCard For(LinkFailure failure, Computer computer, string? detail, bool asksForLocalNetwork, PasswordTrace sent = PasswordTrace.None)
    {
        if (!_cards.TryGetValue(failure, out var make))
        {
            var line = WithoutHome(detail ?? string.Empty);
            var why = line.Length == 0 ? $"{computer.Name} gave no reason. Try again."
                : NamesAddress(line, computer.Host) ? Hidden(line)
                : line;
            return Card(PhoneTone.Error, $"The connection to {computer.Name} stopped", why, _again);
        }

        var card = make(computer);
        if (failure == LinkFailure.ComputerChanged)
        {
            return WithTrace(card, sent);
        }

        return failure == LinkFailure.Unreachable && PrivateHost.Is(computer.Host) ? AtHome(card, computer.Host, asksForLocalNetwork) : card;
    }

    // why: the code says which error it was, and holds no address
    private static string Hidden(string detail)
    {
        var code = ErrorCode.Match(detail);
        var named = code.Success ? $" ({code.Value})" : string.Empty;
        return $"It met an error{named} that this phone can't explain. Run 'sindri doctor' on the computer.";
    }

    /// <summary>Says whether a line of the link names an address: it may be the ssh library's own sentence, and no screen shows one of those.</summary>
    /// <param name="line">The line.</param>
    /// <param name="host">The computer's own host.</param>
    /// <returns>True when the line holds the host as a whole word, an IP address, or a port: in words, or after a name or a bracket. A time of day is none of them.</returns>
    internal static bool NamesAddress(string line, string host) =>
        HasWord(line, host.TrimEnd('.'))   // why: "studio.local." and "studio.local" are one name
        || Ipv4OrPort.IsMatch(line)
        || Colons.Matches(line).Any(static m => IsIpv6(m.Value.TrimEnd('.')) || IsIpv6(m.Value.TrimEnd('.', ':')));

    /// <summary>Writes a home folder as '~', so that a line keeps its reason and loses the person's name.</summary>
    /// <param name="line">The line.</param>
    /// <returns>The line without home folders.</returns>
    internal static string WithoutHome(string line) => HomeFolder.Replace(line, "~");

    // why: a short host, such as "air", is also a piece of ordinary words
    private static bool HasWord(string line, string word) => Regex.IsMatch(
        line,
        @"(?<![\p{L}\p{N}_\-])" + Regex.Escape(word) + @"(?![\p{L}\p{N}_\-])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture,
        TimeSpan.FromSeconds(1));

    private static bool IsIpv6(string word) => IPAddress.TryParse(word, out var address) && address.AddressFamily == AddressFamily.InterNetworkV6;

    // why: a port behind a word counts only when the word starts with a letter and the number has two digits, so that 12:30 and "code:1" don't
    [GeneratedRegex(@"\b\d{1,3}(\.\d{1,3}){3}\b|(?<=\b\p{L}[\p{L}\d\-]*):\d{2,5}\b|\]:\d{1,5}\b|\bport\s+\d{1,5}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Ipv4OrPort { get; }

    [GeneratedRegex(@"/(Users|home)/[^\s/:'"",;)]+", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex HomeFolder { get; }

    [GeneratedRegex(@"\bSND-[A-Z]+-\d{3}\b", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ErrorCode { get; }

    // Words with two colons or more, not cut out of a longer word such as "std::bad_alloc": what an IPv6 address can be.
    [GeneratedRegex(@"(?<![\p{L}\p{N}_])[0-9A-Fa-f.]*(:[0-9A-Fa-f.]*){2,}(?![\p{L}\p{N}_])", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Colons { get; }

    /// <summary>The screen of a step that was not taken because the phone couldn't save it first.</summary>
    /// <returns>The screen.</returns>
    internal static FailureCard NotSaved() => Card(PhoneTone.Error, "This phone couldn't save", "Nothing was put on the computer. Free some space on this phone and try again.", _again);

    /// <summary>The screen of a key that can't be read.</summary>
    /// <param name="why">The phone's own words.</param>
    /// <returns>The screen.</returns>
    internal static FailureCard NoKey(string why) => Card(PhoneTone.Error, "This phone couldn't read its key", $"Unlock the phone and try again. The phone said: {why}.", _again);

    /// <summary>The screen of a computer that can't be reached because the phone itself has no network.</summary>
    /// <returns>The screen.</returns>
    internal static FailureCard NoNetwork(bool connects) => Card(PhoneTone.Warning, "This phone has no network", connects ? "Connect to Wi-Fi or mobile data. Sindri connects when the network is back." : "Connect to Wi-Fi or mobile data.", _again, "z");

    private static FailureCard AtHome(FailureCard card, string host, bool asksForLocalNetwork)
    {
        var away = $"Away from home? {host} only answers on your home network. Connect your VPN first.";
        return asksForLocalNetwork
            ? card with { Lines = [.. card.Lines, away, LocalNetwork], Buttons = [.. card.Buttons, new("Open Settings", FailureAction.OpenSettings, ButtonLook.Plain)] }
            : card with { Lines = [.. card.Lines, away] };
    }

    private static FailureCard WithTrace(FailureCard card, PasswordTrace sent)
    {
        var told = card with { Lines = [.. card.Lines, _traces[sent]] };
        return sent == PasswordTrace.None ? told : told with { Buttons = [card.Buttons[0], new("Remove this phone's key", FailureAction.RemoveKey, ButtonLook.Plain), .. card.Buttons.Skip(1)] };
    }

    /// <summary>The same failure in a few words, for the computer's row.</summary>
    /// <param name="failure">Why the link failed.</param>
    /// <returns>The words.</returns>
    internal static string Short(LinkFailure failure) => _short[failure];

    private static FailureCard Card(PhoneTone tone, string title, string line, FailureButton button, string mark = Stop) => new(tone, mark, title, [line], [button]);
}

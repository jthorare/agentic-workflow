using System.Globalization;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The phone app's own words. The failures have theirs in <see cref="FailureText"/>.</summary>
internal static partial class PhoneLabels
{
    internal const string Computers = "Computers";
    internal const string AddComputer = "Add computer";
    internal const string EditComputer = "Edit computer";
    internal const string EnterPassword = "Enter password";
    internal const string Connect = "Connect";
    internal const string Save = "Save";
    internal const string Edit = "Edit";
    internal const string Done = "Done";
    internal const string Copied = "Copied";
    internal const string CopyLine = "Copy line";
    internal const string CopyRefused = "The line couldn't be copied. Select it and copy it by hand.";
    internal const string CheckingSindri = "Checking Sindri";
    internal const string PairingPhone = "Pairing this phone";
    internal const string OpeningConnection = "Opening the connection";
    internal const string NameMissing = "Give the computer a name.";
    internal const string NameInvalid = "The name is too long. 100 characters is the most.";
    internal const string HostInvalid = "Type the host name or address only, such as studio-mac.local.";
    internal const string UserInvalid = "Type the login name you use on the computer.";
    internal const string PortInvalid = "The port is a number from 1 to 65535.";
    internal const string PasswordMissing = "Type the computer's password.";
    internal const string LockUnavailable = "This phone has no passcode, so Sindri can't lock. Set a passcode in the phone's Settings first.";
    internal const string LockUnchanged = "The check didn't pass, so nothing changed.";
    internal const string LockNotSaved = "This phone couldn't save, so nothing changed. Free some space and try again.";
    internal const string NotConnected = "Not connected.";

    /// <summary>The banner when the phone itself has no network.</summary>
    internal const string NoNetwork = "No network on this phone";
    internal const string LostConnection = "Lost the connection.";

    /// <summary>What to run on a computer without Sindri (README.md, "Setup").</summary>
    internal const string InstallSteps = "git clone https://github.com/jthorare/agentic-workflow.git ~/repos/agentic-workflow\ncd ~/repos/agentic-workflow\n./setup.sh";

    internal static string Reaching(string host) => $"Reaching {host}";

    internal const string OpenSindri = "Open Sindri";

    internal const string SendAnswer = "Send your answer";

    internal const string NotSent = "Your answer didn't go through";
    internal const string CheckAnswer = "Check your answer";

    internal const string QuestionChanged = "The question changed. Check your answer.";

    internal const string ListMoved = "The list moved just as you tapped, so your answer wasn't sent. Tap again.";

    internal const string SendingAnswer = "Sending\u2026";

    internal const string OtherAnswerGoing = "Another answer is still being sent. Wait, then tap again.";

    internal const string ReadingAfterAnswer = "The list is being read again. Wait, then tap again.";

    internal const string CardGone = "This one was answered or changed meanwhile, so your answer wasn't sent.";

    internal const string NoPasscode = "This phone has no passcode, so it can't confirm a yes. Answer on the computer.";

    internal const string ChangeLock = "Change when Sindri locks";

    /// <summary>What the owner check says a yes is for.</summary>
    internal static string Confirm(string choice, string title) => $"{OneLine(choice, 40)}: {OneLine(title, 120)}";

    // An agent wrote these words: no line break or hidden character may change how the question reads.
    private static string OneLine(string text, int most)
    {
        var seen = string.Concat(text.Select(static c => char.IsWhiteSpace(c) ? " " : char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format ? string.Empty : c.ToString()));
        var line = string.Join(' ', seen.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return line.Length <= most ? line : line[..(char.IsHighSurrogate(line[most - 1]) ? most - 1 : most)] + "…";
    }

    internal static string Reached(string host) => $"Reached {host}";

    internal static string SigningIn(string user) => $"Signing in as {user}";

    internal static string SignedIn(string user) => $"Signed in as {user}";

    internal static string StillStarting(string name) => $"{name} is still starting. This phone tries again by itself.";

    internal static string Reconnecting(string name) => $"Reconnecting to {name}…";

    internal const string NoAnswerYet = "no answer yet";
    internal const string KeyUnusable = "this phone can't use its key";
    internal const string Trying = "Trying…";

    internal const string LoadingPage = "Loading…";

    internal const string WaitingForLink = "Waiting for the connection";

    internal static string StillReconnecting(string name, string why) => $"Reconnecting to {name}: {why}";

    internal static string NextTry(int seconds) =>
        seconds > 0 ? string.Create(CultureInfo.InvariantCulture, $"Next try in {seconds} s") : "Trying now";

    internal static string Lost(string? detail) => string.IsNullOrEmpty(detail) ? LostConnection : $"Lost the connection: {detail}";

    internal static string Filled(HostParts parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        var user = parts.User is { } u ? $"user {u}, " : string.Empty;
        var port = parts.Port is { } p ? string.Create(CultureInfo.InvariantCulture, $", port {p}") : string.Empty;
        return $"Filled from what you pasted: {user}host {parts.Host}{port}";
    }

    internal static string KeyNotConfirmed(Computer computer, string why)
    {
        ArgumentNullException.ThrowIfNull(computer);
        return $"This phone couldn't make sure that its key is gone from {computer.Name}, so {computer.Name} stays in the list. {why}";
    }

    internal static string NotForgotten(Computer computer, string why)
    {
        ArgumentNullException.ThrowIfNull(computer);
        return $"This phone couldn't delete what it saved for {computer.Name}, so {computer.Name} stays in the list. Try again. The phone said: {why}.";
    }

    internal static string KeyPlace(Computer computer)
    {
        ArgumentNullException.ThrowIfNull(computer);
        return $"If you remove it from this phone only, this phone's key may still work on {computer.Name}. {ByHand(computer)}";
    }

    internal static string ByHand(Computer computer)
    {
        ArgumentNullException.ThrowIfNull(computer);
        return $"To take the key off by hand, delete its line on that computer. The line ends in {AuthorizedKeyLine.CommentPrefix}{computer.Id} and is normally in ~/.ssh/authorized_keys.";
    }

    internal static string KeysElsewhere(Computer computer, IReadOnlyList<KeyLeft> places)
    {
        ArgumentNullException.ThrowIfNull(computer);
        ArgumentNullException.ThrowIfNull(places);
        var start = places.Any(static p => p.Install is not null)
            ? $"More than one Sindri install answered as {computer.Name}, and this phone can't tell them apart here. Its key may still be on one of them, such as"
            : "This phone's key may still be on";
        return $"{start} {string.Join(", and on ", places.Select(static p => Place(p)))}, so {computer.Name} stays in the list.";
    }

    private static string Place(KeyLeft place) => place switch
    {
        { Install: { } install } => $"{place.User}@{place.Host} with install {install}",
        { Fingerprint: { } fingerprint } => $"{place.User}@{place.Host} with the old fingerprint SHA256:{fingerprint}",
        _ => $"{place.User}@{place.Host}",
    };

    internal static string LockAfter(bool on, TimeSpan after) => (on, after.TotalMinutes) switch
    {
        (false, _) => "Off",
        (true, 0) => "Every time",
        (true, 1) => "After 1 minute",
        (true, var minutes) => string.Create(CultureInfo.InvariantCulture, $"After {minutes:0} minutes"),
    };

    internal static string SetAside(string file) =>
        $"Saved computers couldn't be read. The file is kept on this phone as {file}. This phone's key may still be on those computers.";
}

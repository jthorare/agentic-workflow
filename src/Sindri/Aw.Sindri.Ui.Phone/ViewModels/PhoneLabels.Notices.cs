using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The words about notifications.</summary>
internal static partial class PhoneLabels
{
    /// <summary>Where one computer stands. It reads On only when the computer said that it has the address, and didn't say that it has no Apple key.</summary>
    internal static string NoticeLine(SavedComputer saved, NoticeFault? fault) => fault switch
    {
        NoticeFault.NotKept => "This phone couldn't save, so it didn't send the address. Free some space.",
        NoticeFault.NoAddress => "Apple gave this phone no address for notifications.",
        NoticeFault.Outdated => "Its Sindri is too old for notifications. Update Sindri on it.",
        NoticeFault.Failed => saved.WantsNotices ? "It didn't get the address. Tried again at the next connect." : "It didn't answer. Turned off at the next connect.",
        _ => saved switch
        {
            { WantsNotices: true, AddressConfirmed: true, LacksAppleKey: true } => "Has no Apple key yet. See its Sindri settings.",
            { WantsNotices: true, AddressConfirmed: true } => "Tells this phone when a question waits",
            { WantsNotices: true } => "Turned on at the next connect",
            { MayHoldAddress: true } => "Turned off at the next connect",
            _ => "Off",
        },
    };

    /// <summary>The computer to remove is away, so it can't be told to forget the address.</summary>
    internal static string MayStillHold(Computer computer)
    {
        ArgumentNullException.ThrowIfNull(computer);
        return $"{computer.Name} may still hold this phone's address for notifications. To stop them, run 'sindri remote revoke' on it.";
    }

    /// <summary>The computer to remove is connected, and didn't say that it forgot the address.</summary>
    internal static string AddressNotRemoved(Computer computer)
    {
        ArgumentNullException.ThrowIfNull(computer);
        return $"{computer.Name} didn't say that it forgot this phone's address for notifications, so it stays in the list, with its notifications off. "
            + "If you remove it from this phone only, the address may stay on it until you run 'sindri remote revoke' there.";
    }

    /// <summary>A tapped notification came from a computer that was removed.</summary>
    internal const string TapFromRemoved = "That notification is from a computer you removed from this phone.";

    /// <summary>No saved computer's keychain entry names the install of a tapped notification: it is unknown, or the entry can't be read.</summary>
    internal const string TapFromUnknown = "This phone can't tell which computer that notification is from.";

    /// <summary>A notification was tapped over a page that stays up.</summary>
    internal static string TapOverPage(Computer computer) => $"That notification is from {computer.Name}. It wasn't opened because this page is open.";

    /// <summary>A tapped notification's computer didn't answer.</summary>
    internal static string TapNotReached(Computer computer) => $"Can't reach {computer.Name}. Tap it to try again.";

    /// <summary>A tapped notification's computer has no key from this phone that works.</summary>
    internal static string TapNoKey(Computer computer) => $"{computer.Name} has no key from this phone. Tap it to sign in.";

    /// <summary>Opening a tapped notification's computer would drop what is typed for another one.</summary>
    internal static string TapWouldLoseText(Computer computer, Computer typing) =>
        $"A question waits on {computer.Name}. Opening it drops the text you haven't sent on {typing.Name}.";
}

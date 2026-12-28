using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The words about notifications.</summary>
internal static partial class PhoneLabels
{
    /// <summary>Where one computer stands. It reads On only when the computer said that it has the address, and didn't say that it has no Apple key.</summary>
    internal static string NoticeLine(SavedComputer saved, NoticeFault? fault) => fault switch
    {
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
}

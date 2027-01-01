using System.Globalization;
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
        NoticeFault.Failed => saved.WantsNotices
            ? "It didn't get the address. Tried again at the next connect." : "It didn't answer. Turned off at the next connect.",
        _ => saved switch
        {
            { WantsNotices: true, AddressConfirmed: true, LacksAppleKey: true } => "Has no Apple key yet. Run 'sindri doctor' on it for the steps.",
            { WantsNotices: true, AddressConfirmed: true } => "Sends notifications to this phone",
            { WantsNotices: true } => "Turned on at the next connect",
            { MayHoldAddress: true } => "Turned off at the next connect",
            _ => "Off",
        },
    };

    /// <summary>A tap on a notification can't leave the page that is open.</summary>
    internal const string NoticeWaits = "A notification is waiting. Finish this page and Sindri opens it.";

    /// <summary>A tap on a notification would drop what is typed for another computer.</summary>
    internal static string NoticeWouldDrop(Computer typing)
    {
        ArgumentNullException.ThrowIfNull(typing);
        return $"A notification is waiting. Send or clear your answer on {typing.Name}, then tap its name.";
    }

    /// <summary>No saved computer sent the notification.</summary>
    internal const string NoticeUnknown = "That notification is from a computer this phone isn't paired with.";

    /// <summary>A pull request's notification, while the phone has no page for it.</summary>
    internal static string PullReady(string repo, int number) =>
        string.Create(CultureInfo.InvariantCulture, $"{repo} #{number} is ready. Review it on your computer.");

    /// <summary>The question a kept reply was for is gone, or its box holds other text. The reply is shown, so it can be copied.</summary>
    internal static string ReplyHasNoPlace(string reply) => $"Your reply wasn't placed, because its question changed or has other text. You wrote: {reply}";

    /// <summary>What the owner check says when replies to the Mate are allowed from a notification.</summary>
    internal const string AllowMateReplies = "Allow replies to Mate from notifications";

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

using Aw.Kernel.Ids;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>Everything the head hands the phone app.</summary>
/// <param name="Link">The ports the ssh link runs on.</param>
/// <param name="DeviceName">The name this phone shows on the computer when it pairs.</param>
/// <param name="Store">The app's settings.</param>
/// <param name="Lock">The owner check.</param>
/// <param name="System">The phone itself.</param>
/// <param name="Notices">The phone's notifications.</param>
/// <param name="Clipboard">The clipboard.</param>
/// <param name="Ids">The ids of new computers.</param>
/// <param name="Clock">The clock.</param>
public sealed record PhonePorts(
    LinkPorts Link, string DeviceName, IPhoneStore Store, IAppLock Lock, IPhoneSystem System, IPhoneNotices Notices,
    IClipboard Clipboard, IIdGenerator Ids, TimeProvider Clock)
{
    /// <summary>Gets the handler that calls Sindri through the forward, or null for the app's own. A test sets one with canned answers.</summary>
    public HttpMessageHandler? Sindri { get; init; }

    /// <summary>Gets a value indicating whether a lost link tries again while the app is on the screen, as the app does. A test of a link that gave up sets false.</summary>
    public bool KeepTrying { get; init; } = true;
}

using Aw.Kernel.Ids;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>Everything the head hands the phone app.</summary>
/// <param name="Link">The ports the ssh link runs on.</param>
/// <param name="DeviceName">The name this phone shows on the computer when it pairs.</param>
/// <param name="Store">The app's settings.</param>
/// <param name="Lock">The owner check.</param>
/// <param name="System">The phone itself.</param>
/// <param name="Clipboard">The clipboard.</param>
/// <param name="Ids">The ids of new computers.</param>
/// <param name="Clock">The clock.</param>
public sealed record PhonePorts(LinkPorts Link, string DeviceName, IPhoneStore Store, IAppLock Lock, IPhoneSystem System, IClipboard Clipboard, IIdGenerator Ids, TimeProvider Clock)
{
    /// <summary>Gets the client that calls Sindri through the forward, or null for the app's own. A test sets one with canned answers.</summary>
    public HttpClient? Sindri { get; init; }

    /// <summary>Gets the terminal socket to use instead of the real one. A test sets a fake.</summary>
    internal ITerminalConnector? Terminals { get; init; }
}

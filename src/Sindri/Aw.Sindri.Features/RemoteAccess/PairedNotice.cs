using System.Globalization;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Core.Workflow.Engine.Effects;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>
/// Tells the owner that a device was paired: a line in notifications.jsonl and, on macOS, a banner. It names the device, the time, who let it in and how to remove it,
/// and holds no pair code, credential or address. A notice that fails leaves the pairing as it is: the device already holds its credential.
/// </summary>
/// <param name="store">The paired devices, to say when this name was removed before.</param>
/// <param name="notices">The desk's notices.</param>
internal sealed class PairedNotice(IPairedDeviceStore store, IDeskNotices notices)
{
    internal async ValueTask Send(PairedDevice device)
    {
        var devices = await store.Devices(CancellationToken.None).ConfigureAwait(false);
        var again = devices.IsSuccess && devices.Value.Any(d => d.Id != device.Id && d.RevokedAt is not null && string.Equals(d.Name, device.Name, StringComparison.Ordinal));
        var text = string.Create(CultureInfo.InvariantCulture,
            $"A device was paired with Sindri: '{device.Name}', {device.PairedAt.UtcDateTime:yyyy-MM-dd HH:mm} UTC, let in by {device.PairedBy}.{(again ? " A device with this name was removed before." : string.Empty)} Remove it: sindri remote revoke {device.Id.Value}");
        var item = ItemKey.From("PAIR-" + device.Id.Value[(device.Id.Value.IndexOf('_', StringComparison.Ordinal) + 1)..]);
        var notice = new DeskNotice("remote-paired:" + device.Id.Value, InstanceAddress.From(item.Value + "/pairing/1"), item, NoticeClass.Interrupt, text, device.PairedAt,
            DeepLink: "home/needs-you", ItemTitle: "A device was paired");
        try
        {
            _ = await notices.Send(notice, CancellationToken.None).ConfigureAwait(false);   // why: the client may hang up now; the owner is still told
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // the pairing stands; 'sindri remote status' lists the device
        }
    }
}

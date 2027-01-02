using System.Collections.ObjectModel;
using System.Globalization;
using Aw.Sindri.Contracts;

namespace Aw.Sindri.Ui.ViewModels.Remote;

/// <summary>The paired devices of the Remote access card (<see cref="RemoteAccessViewModel"/>, continued): their rows and the words of a removal.</summary>
internal sealed partial class RemoteAccessViewModel
{
    // why: the same words as 'sindri remote revoke' prints (RemoteVerbs.RevokedText); Sindri never edits ~/.ssh itself
    private const string LockOut = "If it's lost, also take its key out of ~/.ssh/authorized_keys on this computer (a phone's line ends in sindri-phone:), or change your password if it signed in with one.";

    /// <summary>The devices that are not removed.</summary>
    public ObservableCollection<RemoteDeviceItem> Devices { get; } = [];

    /// <summary>True when there is no device to list.</summary>
    public bool HasNoDevices => Devices.Count == 0;

    /// <summary>The question before a device is removed; empty when none is asked. A removed phone keeps its ssh sign-in, so the question says so.</summary>
    public string RemoveQuestion => Devices.FirstOrDefault(d => string.Equals(d.Id, _asked, StringComparison.Ordinal)) is { } device
        ? "Remove " + device.Label + "? This ends its access to Sindri now. The phone can still sign in to this computer over ssh and pair again. " + LockOut
        : string.Empty;

    /// <summary>True while the question is shown.</summary>
    public bool IsAskingRemove => RemoveQuestion.Length > 0;

    /// <summary>What still has to be done after a removal; it stays until the next action.</summary>
    public string RemovedText => _removed is null ? string.Empty : _removed + " was removed. It can still sign in to this computer over ssh and pair again. " + LockOut;

    /// <summary>True while that is shown.</summary>
    public bool HasRemoved => _removed is not null;

    private void Show(RemoteStatusView status)
    {
        _status = status;
        var now = clock.GetUtcNow();
        var live = status.Devices.Where(d => d.RevokedAt is null).ToList();
        for (var i = Devices.Count - 1; i >= 0; i--)
        {
            if (!live.Exists(d => string.Equals(d.Id, Devices[i].Id, StringComparison.Ordinal)))
            {
                Devices.RemoveAt(i);
            }
        }

        for (var i = 0; i < live.Count; i++)
        {
            var device = live[i];
            var row = Devices.FirstOrDefault(r => string.Equals(r.Id, device.Id, StringComparison.Ordinal));
            if (row is null)
            {
                row = new RemoteDeviceItem(device.Id);
                Devices.Insert(Math.Min(i, Devices.Count), row);
            }

            var name = OneLine(device.Name);
            var twin = live.Where(d => string.Equals(OneLine(d.Name), name, StringComparison.Ordinal)).Skip(1).Any();
            row.Update(name, Detail(device, now), twin ? name + ", paired " + When(device.PairedAt) : name);
        }

        MarkAsked();
        Notify();
    }

    // The row whose removal is being asked about hides its own Remove button.
    private void MarkAsked()
    {
        foreach (var row in Devices)
        {
            row.IsAsked = string.Equals(row.Id, _asked, StringComparison.Ordinal);
        }
    }

    private string Detail(RemoteDeviceRowView device, DateTimeOffset now)
    {
        var used = device.ExpiresAt <= now ? "expired" : device.LastSeenAt is { } seen ? "last used " + When(seen) : "not used yet";
        return "Paired " + When(device.PairedAt) + " · " + used;
    }

    private string When(DateTimeOffset time) => TimeZoneInfo.ConvertTime(time, clock.LocalTimeZone).ToString("d MMM HH:mm", CultureInfo.InvariantCulture);
}

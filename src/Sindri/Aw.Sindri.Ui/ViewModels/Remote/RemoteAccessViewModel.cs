using System.Globalization;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Components;
using Aw.Sindri.Ui.ViewModels.Linear;

namespace Aw.Sindri.Ui.ViewModels.Remote;

/// <summary>
/// Settings' Remote access card: on or off, what listens, the paired devices (each removable, after a question) and whether the computer stays awake.
/// Pairing appends no event, so a phone that pairs while the page is open shows on the next read.
/// </summary>
/// <param name="url">The API's base URL, or null while it isn't known.</param>
/// <param name="api">The API.</param>
/// <param name="clock">The clock; times are worded in its time zone.</param>
/// <param name="clipboard">Where Copy puts the ssh command.</param>
/// <param name="mac">Whether this computer is a Mac, where ssh is off until a person turns it on.</param>
#pragma warning disable
internal sealed class RemoteAccessViewModel(Func<Uri?> url, ISindriApi api, TimeProvider clock, IClipboard clipboard, bool mac) : ObservableObject
{
    private RemoteStatusView? _status;
    private string? _asked;
    private int _reads;

    /// <summary>The card's heading.</summary>
    public string Title { get; } = "Remote access";

    /// <summary>The line under the heading.</summary>
    public string Intro { get; } = "Use Sindri from your phone. It comes in over ssh, and only devices you paired get an answer.";

    /// <summary>The heading over the devices.</summary>
    public string DevicesTitle { get; } = "Paired devices";

    /// <summary>The line shown with no device.</summary>
    public string NoDevicesText => _status is { Enabled: true, Listening: true }
        ? "No device is paired. 'sindri remote pair' makes a code."
        : "No device is paired. 'sindri remote pair' makes a code once remote access is on and the port is open.";

    /// <summary>False until Sindri answered, and on a Sindri without the routes: the card is not drawn.</summary>
    public bool IsAvailable => HasStatus || HasError;

    /// <summary>False while no status was read (a refused read): no switch and no devices, only the reason.</summary>
    public bool HasStatus => _status is not null;

    /// <summary>Whether remote access is on.</summary>
    public bool IsOn => _status?.Enabled ?? false;

    /// <summary>The switch button's label.</summary>
    public string ToggleText => IsOn ? "Turn off" : "Turn on";

    /// <summary>What listens.</summary>
    public string StatusLine => _status switch
    {
        null => string.Empty,
        { Enabled: false } => "Remote access is off.",
        { Listening: true } s => string.Create(CultureInfo.InvariantCulture, $"Listening on 127.0.0.1:{s.RemotePort}, for ssh tunnels only."),
        { ClosedReason: { } why } => "The port is closed: " + OneLine(why),
        _ => "The port is still opening.",
    };

    public string PortText => string.Empty;
    public bool HasHowTo => false;
    public string PhoneText => string.Empty;
    public string MacText => string.Empty;
    public string OtherTitle => string.Empty;
    public string OtherText => string.Empty;
    public string TargetText => string.Empty;
    public CopyAction Copy { get; } = new(clipboard, clock, "Copy the ssh command");
    public Task CopyTunnel(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>The ssh command that reaches the port; empty while it is closed.</summary>
    public string TunnelText => _status is { Enabled: true, Listening: true } s ? s.Tunnel : string.Empty;

    /// <summary>True when the command is drawn.</summary>
    public bool HasTunnel => TunnelText.Length > 0;

    /// <summary>Whether the computer stays awake; empty while Sindri does not say.</summary>
    public string SleepText => _status?.Sleep switch
    {
        "kept-awake" => "This computer stays awake while remote access is on.",
        "switched-off" => "This computer may sleep: remote.stayAwake is off in the profile.",
        "on-battery" => "This computer may sleep while it runs on battery.",
        "no-tool" => "This computer may sleep: Sindri found no tool to keep it awake.",
        _ => string.Empty,
    };

    /// <summary>True when the sleep line is drawn.</summary>
    public bool HasSleep => SleepText.Length > 0;

    /// <summary>The devices that are not removed.</summary>
    public IReadOnlyList<RemoteDeviceItem> Devices { get; private set; } = [];

    /// <summary>True when there is no device to list.</summary>
    public bool HasNoDevices => Devices.Count == 0;

    /// <summary>The question before a device is removed; empty when none is asked.</summary>
    public string RemoveQuestion => Devices.FirstOrDefault(d => string.Equals(d.Id, _asked, StringComparison.Ordinal)) is { } device
        ? "Remove " + device.Name + "? It has to pair again to get back in."
        : string.Empty;

    /// <summary>True while the question is shown.</summary>
    public bool IsAskingRemove => RemoveQuestion.Length > 0;

    /// <summary>The last failure; empty otherwise.</summary>
    public string ErrorText { get; private set; } = string.Empty;

    /// <summary>True when the failure is drawn.</summary>
    public bool HasError => ErrorText.Length > 0;

    /// <summary>True while a write runs.</summary>
    public bool IsBusy { get; private set; }

    internal async Task Refresh(CancellationToken cancellationToken)
    {
        if (url() is not { } address)
        {
            return;
        }

        var read = ++_reads;
        var status = await api.RemoteStatus(address, cancellationToken).ConfigureAwait(true);
        if (read != _reads)
        {
            return;   // a newer read or write answers
        }

        if (status.IsError)
        {
            ErrorText = OlderSindri.IsNotServed(status.Error) ? string.Empty : status.Error.Message;
            Notify();
            return;
        }

        ErrorText = string.Empty;
        Show(status.Value);
    }

    internal Task Toggle(CancellationToken cancellationToken) => Write(
        async address =>
        {
            var answer = await api.SetRemote(address, !IsOn, cancellationToken).ConfigureAwait(true);
            if (answer.IsError)
            {
                return answer.Error.Message;
            }

            _reads++;
            Show(answer.Value);
            return string.Empty;
        });

    internal void AskRemove(string device)
    {
        _asked = device;
        Notify();
    }

    internal void KeepDevice()
    {
        _asked = null;
        Notify();
    }

    internal Task Remove(CancellationToken cancellationToken) => _asked is not { } device
        ? Task.CompletedTask
        : Write(async address =>
        {
            var removed = await api.RevokeRemoteDevice(address, device, cancellationToken).ConfigureAwait(true);
            if (removed.IsError)
            {
                return removed.Error.Message;
            }

            _asked = null;
            await Refresh(cancellationToken).ConfigureAwait(true);
            return ErrorText;
        });

    /// <summary>Shows that a click failed in a way the API did not answer.</summary>
    internal void Crashed()
    {
        ErrorText = "That did not work. Try again.";
        Notify();
    }

    // One write at a time: a second click while one runs does nothing.
    private async Task Write(Func<Uri, Task<string>> call)
    {
        if (IsBusy || url() is not { } address)
        {
            return;
        }

        IsBusy = true;
        ErrorText = string.Empty;
        Notify();
        try
        {
            ErrorText = await call(address).ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
            Notify();
        }
    }

    private void Show(RemoteStatusView status)
    {
        _status = status;
        var now = clock.GetUtcNow();
        Devices = [.. status.Devices.Where(d => d.RevokedAt is null).Select(d => new RemoteDeviceItem(d.Id, OneLine(d.Name), Detail(d, now)))];
        Notify();
    }

    private string Detail(RemoteDeviceRowView device, DateTimeOffset now)
    {
        var used = device.ExpiresAt <= now ? "expired" : device.LastSeenAt is { } seen ? "last used " + When(seen) : "not used yet";
        return "Paired " + When(device.PairedAt) + " · " + used;
    }

    private string When(DateTimeOffset time) => TimeZoneInfo.ConvertTime(time, clock.LocalTimeZone).ToString("d MMM HH:mm", CultureInfo.InvariantCulture);

    // A device names itself: no control character or line break of its name reaches the page.
    private static string OneLine(string text) => string.Join(' ', new string([.. text.Select(c => char.IsControl(c) ? ' ' : c)]).Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private void Notify() => OnChanged(string.Empty);
}

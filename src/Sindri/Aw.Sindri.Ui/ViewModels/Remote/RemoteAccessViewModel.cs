using System.Globalization;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Components;
using Aw.Sindri.Ui.ViewModels.Linear;

namespace Aw.Sindri.Ui.ViewModels.Remote;

/// <summary>
/// Settings' Remote access card: on or off, what listens, the paired devices (each removable, after a question) and whether the computer stays awake.
/// The phone app builds its own ssh tunnel, so the command is only for another computer.
/// Pairing appends no event, so a phone that pairs while the page is open shows on the next read.
/// </summary>
/// <param name="url">The API's base URL, or null while it isn't known.</param>
/// <param name="api">The API.</param>
/// <param name="clock">The clock; times are worded in its time zone.</param>
/// <param name="clipboard">Where Copy puts the ssh command.</param>
/// <param name="mac">Whether this computer is a Mac, where ssh is off until a person turns it on.</param>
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
    public string NoDevicesText => HasHowTo ? "No device is paired yet. A phone shows up here once it has connected." : "No device is paired yet.";

    /// <summary>False until Sindri answered, and on a Sindri without the routes: the card is not drawn.</summary>
    public bool IsAvailable => HasStatus || HasError;

    /// <summary>False while no status was read (a refused read): no switch and no devices, only the reason.</summary>
    public bool HasStatus => _status is not null;

    /// <summary>Whether remote access is on.</summary>
    public bool IsOn => _status?.Enabled ?? false;

    /// <summary>The switch button's label.</summary>
    public string ToggleText => IsOn ? "Turn off" : "Turn on";

    /// <summary>On, off, or why the port isn't open.</summary>
    public string StatusLine => _status switch
    {
        null => HasError ? "Remote access can't be shown." : string.Empty,
        { Enabled: false } => "Remote access is off.",
        { Listening: true } => "Remote access is on.",
        { ClosedReason: { } why } => "Remote access is on, but the port is closed: " + OneLine(why),
        _ => "Remote access is on. The port is still opening.",
    };

    /// <summary>What listens, as detail; empty while nothing does.</summary>
    public string PortText => _status is { Enabled: true, Listening: true } s ? string.Create(CultureInfo.InvariantCulture, $"Listening on 127.0.0.1:{s.RemotePort}, for ssh tunnels only.") : string.Empty;

    /// <summary>True while the port is open: only then does the card say how to connect.</summary>
    public bool HasHowTo => _status is { Enabled: true, Listening: true };

    /// <summary>What a person does on the phone.</summary>
    public string PhoneText { get; } = "In the iPhone app, add this computer: a name, its address, your user name and your password. The phone makes the ssh tunnel itself.";

    /// <summary>On a Mac, the setting ssh needs; empty elsewhere. The page only says it and switches nothing.</summary>
    public string MacText { get; } = mac ? "On this Mac, ssh needs Remote Login switched on: System Settings, General, Sharing." : string.Empty;

    /// <summary>True when the Mac line is drawn.</summary>
    public bool HasMacText => MacText.Length > 0;

    /// <summary>The heading over the ssh command.</summary>
    public string OtherTitle { get; } = "From another computer";

    /// <summary>What a person does with the command.</summary>
    public string OtherText => _status is { } s
        ? string.Create(CultureInfo.InvariantCulture, $"Run this there, open http://127.0.0.1:{s.RemotePort}/app in its browser, and enter a code from 'sindri remote pair' run on this computer.")
        : string.Empty;

    /// <summary>The ssh command that reaches the port; empty while it is closed.</summary>
    public string TunnelText => _status is { Enabled: true, Listening: true } s ? s.Tunnel : string.Empty;

    /// <summary>Which part of the command to change: its target is this computer's own idea of its name.</summary>
    public string TargetText => TunnelText.Length == 0 ? string.Empty : "Change " + TunnelText[(TunnelText.LastIndexOf(' ') + 1)..] + " if the other computer reaches this one by another name.";

    /// <summary>The command's copy button.</summary>
    public CopyAction Copy { get; } = new(clipboard, clock, "Copy the ssh command");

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

    public string HelpText => string.Empty;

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

    public string RemovedText => string.Empty;

    internal Task Watch(Func<bool> shown, CancellationToken cancellationToken) => Task.CompletedTask;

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

    internal Task CopyTunnel(CancellationToken cancellationToken) => Copy.Run(TunnelText, cancellationToken);

    internal void AskRemove(string device)
    {
        _asked = device;
        MarkAsked();
        Notify();
    }

    internal void KeepDevice()
    {
        _asked = null;
        MarkAsked();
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
        MarkAsked();
        Notify();
    }

    // The row whose removal is being asked about hides its own Remove button.
    private void MarkAsked() => Devices = [.. Devices.Select(d => d with { IsAsked = string.Equals(d.Id, _asked, StringComparison.Ordinal) })];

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

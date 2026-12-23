using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels.Remote;

/// <summary>The words of the Remote access card (<see cref="RemoteAccessViewModel"/>, continued).</summary>
internal sealed partial class RemoteAccessViewModel
{
    /// <summary>The card's heading.</summary>
    public string Title { get; } = "Remote access";

    /// <summary>The line under the heading.</summary>
    public string Intro { get; } = "Use Sindri from your phone. It comes in over ssh, and only devices you paired get an answer.";

    /// <summary>The heading over the devices.</summary>
    public string DevicesTitle { get; } = "Paired devices";

    /// <summary>The line shown with no device.</summary>
    public string NoDevicesText => HasHowTo ? "No device is paired yet. A phone shows up here once it has connected." : "No device is paired yet.";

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

    /// <summary>The heading over the ssh command.</summary>
    public string OtherTitle { get; } = "From another computer";

    /// <summary>What a person does with the command.</summary>
    public string OtherText => _status is { } s
        ? string.Create(CultureInfo.InvariantCulture, $"Run this there, open http://127.0.0.1:{s.RemotePort}/app in its browser, and enter a code from 'sindri remote pair' run on this computer. That page pairs the browser and shows your boards and sessions.")
        : string.Empty;

    /// <summary>The ssh command that reaches the port; empty while it is closed.</summary>
    public string TunnelText => _status is { Enabled: true, Listening: true } s ? s.Tunnel : string.Empty;

    /// <summary>Which part of the command to change: its target is this computer's own idea of its name.</summary>
    public string TargetText => TunnelText.Length == 0 ? string.Empty : "Change " + TunnelText[(TunnelText.LastIndexOf(' ') + 1)..] + " if the other computer reaches this one by another name.";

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
}

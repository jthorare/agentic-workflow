using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Connections;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>
/// Which host the app shows (<see cref="ShellViewModel"/>, continued): the local preference <see cref="UiPreferences.CurrentHost"/> (null is this computer), kept in step with the
/// head's <see cref="CurrentHostSelection"/> that its endpoint and token sources read. The control plane follower's own re-read then moves the app to the other server.
/// </summary>
internal sealed partial class ShellViewModel
{
    private CurrentHostSelection? _hostSelection;

    /// <summary>The host the app shows; null for this computer, and for a head that can't switch.</summary>
    public string? CurrentHost => _hostSelection is null ? null : _preferences.CurrentHost;

    /// <summary>True while the app shows a remote host.</summary>
    public bool IsRemoteHost => CurrentHost is not null;

    /// <summary>True while the app shows this computer: the Not running card's start controls apply.</summary>
    public bool IsThisComputer => !IsRemoteHost;

    /// <summary>The Not running card's line for a remote host: "Showing box (not connected)."; empty on this computer.</summary>
    public string NotConnectedHostText => CurrentHost is { } host ? Labels.RemoteHostNotConnected(host) : string.Empty;

    /// <summary>The Use this computer button's label.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string UseThisComputerText => Labels.RemoteHostUseThisComputer;
#pragma warning restore CA1822, MA0041

    /// <summary>The Use this computer button's accessible name: its words, then what it leaves.</summary>
    public string UseThisComputerName => CurrentHost is { } host ? Labels.RemoteHostUseThisComputer + ", leaves " + host : Labels.RemoteHostUseThisComputer;

    /// <summary>Points the app at a host, or at this computer with null. The choice is remembered across runs.</summary>
    /// <param name="host">The ssh host, or null for this computer.</param>
    internal void UseHost(string? host)
    {
        var next = RemoteHostName.IsValid(host) ? host : null;
        Remember(p => p with { CurrentHost = next });
        ApplyStoredHost();
    }

    private void InitRemoteHosts(WindowPorts window)
    {
        _hostSelection = window.HostSelection;
        var remote = new RemoteHostsViewModel(window.RemoteHosts, UseHost);
        Connections.Remote = remote;
        PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(IsConnections), StringComparison.Ordinal) && IsConnections)
            {
                _ = remote.Load(CancellationToken.None);   // keepers started from a terminal show up when the page opens
            }
        };
    }

    // Hands the stored choice to the head's sources and the section, and tells the views (the Not running card's remote line, the section's In use mark).
    private void ApplyStoredHost()
    {
        _hostSelection?.Set(CurrentHost);
        Connections.Remote?.SetCurrent(CurrentHost);
        Changed(nameof(CurrentHost), nameof(IsRemoteHost), nameof(IsThisComputer), nameof(NotConnectedHostText), nameof(UseThisComputerName));
    }
}

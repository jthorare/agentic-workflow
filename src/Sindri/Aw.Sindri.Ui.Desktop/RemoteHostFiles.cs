using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Desktop;

/// <summary>
/// Where 'sindri remote connect' keeps a host's files on this machine: remote/hosts/&lt;host&gt;/control.json (only while the tunnel is up; the same shape as
/// the local control.json) and device.token (the credential the app sends as its X-Sindri-Token for that host). The app reads both, never writes them.
/// </summary>
/// <param name="home">Sindri's state folder.</param>
internal sealed class RemoteHostFiles(string home)
{
    internal const string ControlFile = "control.json";
    internal const string TokenFile = "device.token";

    /// <summary>The host's control.json, or null when <paramref name="host"/> can't name a folder (so a stored value never walks out of the hosts folder).</summary>
    /// <param name="host">The ssh host.</param>
    /// <returns>The path, or null.</returns>
    internal string? Control(string host) => RemoteHostName.IsValid(host) ? Path.Combine(home, "remote", "hosts", host, ControlFile) : null;

    /// <summary>The host's device token file, or null when <paramref name="host"/> can't name a folder.</summary>
    /// <param name="host">The ssh host.</param>
    /// <returns>The path, or null.</returns>
    internal string? Token(string host) => RemoteHostName.IsValid(host) ? Path.Combine(home, "remote", "hosts", host, TokenFile) : null;
}

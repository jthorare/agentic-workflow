using System.Globalization;
using System.Text;
using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Features.DisconnectRemoteHost;
using Aw.Sindri.Features.ListRemoteHosts;

namespace Aw.Sindri.Host.Commands;

/// <summary>The plain-text lines of 'sindri remote connect|list|disconnect'. A device token or a pair code is never in any of them.</summary>
internal static class TunnelText
{
    /// <summary>Tells whether a change is written at all.</summary>
    /// <param name="status">The change.</param>
    /// <param name="json">Whether the output is JSON.</param>
    /// <returns>True when it is.</returns>
    internal static bool Printed(TunnelStatus status, bool json) => !(json && status.SindriStarting);

    /// <summary>One change of a tunnel, as a line.</summary>
    /// <param name="status">The change.</param>
    /// <returns>The line, with its newline.</returns>
    internal static string Line(TunnelStatus status) => status.Phase switch
    {
        TunnelPhase.Connecting when status.SindriStarting => $"Sindri on {status.Host} is still starting. This command tries again by itself.\n",
        TunnelPhase.Connecting => $"connecting to {status.Host}\n",
        TunnelPhase.Connected => string.Create(CultureInfo.InvariantCulture, $"connected: {status.Host} at http://127.0.0.1:{status.LocalPort} (Ctrl-C ends the tunnel; the host's Sindri keeps running)\n"),
        TunnelPhase.Reconnecting => $"reconnecting to {status.Host}: {status.Code} {status.Reason}\n",
        TunnelPhase.NeedsYou => $"needs you: {status.Code} {status.Reason}\n",
        TunnelPhase.Disconnected or _ => $"disconnected from {status.Host}\n",
    };

    /// <summary>The hosts as a table, then the ssh config aliases not added yet.</summary>
    /// <param name="listed">The list.</param>
    /// <returns>The text.</returns>
    internal static string List(ListRemoteHostsResponse listed)
    {
        var text = new StringBuilder();
        if (listed.Hosts.Count == 0)
        {
            _ = text.AppendLine("no hosts yet (add one: sindri remote connect <ssh host>)");
        }

        foreach (var host in listed.Hosts)
        {
            var where = host.LocalPort is { } port ? string.Create(CultureInfo.InvariantCulture, $"  http://127.0.0.1:{port}") : string.Empty;
            var why = host.Code is null ? string.Empty : $"  {host.Code} {host.Reason}";
            _ = text.AppendLine(CultureInfo.InvariantCulture, $"{host.Host,-24} {Word(host.Phase),-13} {host.Target ?? "-"}{where}{why}");
        }

        if (listed.Suggestions.Count > 0)
        {
            _ = text.AppendLine(CultureInfo.InvariantCulture, $"in your ssh config, not added: {string.Join(", ", listed.Suggestions)}");
        }

        return text.ToString();
    }

    /// <summary>What a disconnect did, as a line.</summary>
    /// <param name="done">The result.</param>
    /// <returns>The line.</returns>
    internal static string Done(DisconnectRemoteHostResponse done) => (done.Stopped, done.Forgotten) switch
    {
        (true, true) => $"disconnected from {done.Host} and forgot it: the next connect pairs anew",
        (true, false) => $"disconnected from {done.Host}",
        (false, true) => $"forgot {done.Host}: the next connect pairs anew",
        _ => $"{done.Host} was not connected",
    };

    private static string Word(TunnelPhase phase) => phase switch
    {
        TunnelPhase.Connecting => "connecting",
        TunnelPhase.Connected => "connected",
        TunnelPhase.Reconnecting => "reconnecting",
        TunnelPhase.NeedsYou => "needs you",
        TunnelPhase.Disconnected or _ => "disconnected",
    };
}

using System.Text;
using Aw.Kernel.Json;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Api;

/// <summary>Reads what the 'sindri remote' commands print on stdout with --json. Both reads are pure: a line that isn't theirs reads as null, never as an exception.</summary>
public static class RemoteHostWire
{
    /// <summary>Reads one state line of 'sindri remote connect --json'.</summary>
    /// <param name="line">One line of stdout.</param>
    /// <returns>The host's row (target and pairing unknown), or null for a line that isn't a state line (garbage, no host, an unknown phase).</returns>
    public static RemoteHostRow? ParseStatusLine(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        var read = AwJson.Deserialize<KeeperLineView>(Encoding.UTF8.GetBytes(line), SindriApiClient.Json);
        if (read.IsError || read.Value is not { Host: { Length: > 0 } host } view || Phase(view.Phase) is not { } phase)
        {
            return null;
        }

        return new RemoteHostRow(host, phase, localPort: view.LocalPort, code: view.Code, reason: view.Reason, paired: phase == RemoteHostPhase.Connected);
    }

    /// <summary>Reads the whole output of 'sindri remote list --json'.</summary>
    /// <param name="json">The output.</param>
    /// <returns>The list, or null when it isn't one. A host with no name or an unknown phase is left out.</returns>
    public static RemoteHostList? ParseList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        var read = AwJson.Deserialize<RemoteHostListView>(Encoding.UTF8.GetBytes(json), SindriApiClient.Json);
        if (read.IsError)
        {
            return null;
        }

        var hosts = (read.Value.Hosts ?? [])
            .Select(static h => h.Host is { Length: > 0 } name && Phase(h.Phase) is { } phase
                ? new RemoteHostRow(name, phase, h.Target, h.LocalPort, h.Paired ?? false, h.Code, h.Reason)
                : null)
            .OfType<RemoteHostRow>()
            .ToList();
        var suggestions = (read.Value.Suggestions ?? []).Where(static s => !string.IsNullOrWhiteSpace(s)).ToList();
        return new RemoteHostList(hosts, suggestions);
    }

    private static RemoteHostPhase? Phase(string? word) => word switch
    {
        "disconnected" => RemoteHostPhase.Disconnected,
        "connecting" => RemoteHostPhase.Connecting,
        "connected" => RemoteHostPhase.Connected,
        "reconnecting" => RemoteHostPhase.Reconnecting,
        "needsYou" => RemoteHostPhase.NeedsYou,
        _ => null,
    };
}

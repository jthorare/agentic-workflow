using System.Globalization;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Text;
using Aw.Sindri.Contracts.Routes;
using Aw.Sindri.Contracts.Sessions.Http;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri remote status', 'sindri remote on', 'sindri remote off', 'sindri remote pair' and 'sindri remote revoke &lt;device&gt;' (boards PR 13), each with
/// --json: clients of the /sindri/remote routes. 'status' never starts the control plane; the other four may start it. A person or an agent session runs each
/// one; 'pair' is refused (SND-AUTH-002) to a caller that may be sandboxed. The remote port is reached through an ssh tunnel only (issue 5561), so 'status', 'on' and 'pair' print the ssh command to run on the
/// other machine. A device's name was typed on that device, so it is escaped always and fenced as untrusted when stdout isn't a terminal.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verbs write.</param>
/// <param name="ensureRunning">Starts the control plane (true: this verb may launch it) or names why not; null: never start it.</param>
/// <param name="stdoutIsTerminal">Whether stdout is a terminal; the default asks the console.</param>
internal sealed class RemoteVerbs(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null, Func<bool>? stdoutIsTerminal = null)
{
    internal const string Usage = "usage: sindri remote status [--json] | remote on [--json] | remote off [--json] | remote pair [--json] | remote revoke <device> [--json]";

    /// <summary>What 'remote status --json' prints when no control plane answers: the same keys as the route's answer, with nothing known.</summary>
    internal const string DownJson = """{"enabled":null,"running":false,"listening":false,"closedReason":null,"remotePort":null,"installId":null,"version":null,"tunnel":null,"url":null,"devices":[]}""";

    /// <summary>What 'remote status' prints when no control plane answers.</summary>
    internal const string DownText = "remote access: unknown, Sindri is not running here (start it: sindri --headless)\n";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (RemoteVerbLine.Parse(args) is not { } line)
        {
            return await output.Error(SindriErrors.InvalidInput.With(Usage)).ConfigureAwait(false);
        }

        var down = ensureRunning is null ? null : await ensureRunning(line.OwnerWrite, ct).ConfigureAwait(false);
        if (down is not null && line.Verb == "status")
        {
            // why: a client asks this over ssh before it opens a tunnel, so "nothing runs here" is an answer (exit 1), not an error
            return line.Json ? await output.Raw(Encoding.UTF8.GetBytes(DownJson), 1).ConfigureAwait(false) : await output.Text(DownText, 1).ConfigureAwait(false);
        }

        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        return await Call(line, ct).ConfigureAwait(false);
    }

    private async Task<int> Call(RemoteVerbLine line, CancellationToken ct)
    {
        var fence = !(stdoutIsTerminal?.Invoke() ?? !Console.IsOutputRedirected);
        return line.Verb switch
        {
            "status" => await Show(await client.Get<RemoteStatusResponse>(SindriRoutes.RemoteStatus, ct).ConfigureAwait(false), line.Json, s =>
                StatusText(s, fence), static s => s is { Enabled: true, Listening: true } ? 0 : 1).ConfigureAwait(false),
            "on" => await Show(await client.Post<object?, RemoteStatusResponse>(SindriRoutes.RemoteOn, body: null, ct).ConfigureAwait(false), line.Json, s =>
                StatusText(s, fence)).ConfigureAwait(false),
            "off" => await Show(await client.Post<object?, RemoteStatusResponse>(SindriRoutes.RemoteOff, body: null, ct).ConfigureAwait(false), line.Json, s =>
                StatusText(s, fence)).ConfigureAwait(false),
            "pair" => await Show(await client.Post<object?, MintPairCodeResponse>("/sindri/remote/pair-codes", body: null, ct).ConfigureAwait(false), line.Json, PairText).ConfigureAwait(false),
            _ => await Show(await client.Post<object?, RevokeDeviceResponse>($"/sindri/remote/devices/{Uri.EscapeDataString(line.Device ?? string.Empty)}/revoke", body: null, ct).ConfigureAwait(false),
                line.Json, r => RevokedText(r, fence)).ConfigureAwait(false),
        };
    }

    internal static string StatusText(RemoteStatusResponse status, bool fence)
    {
        ArgumentNullException.ThrowIfNull(status);
        var text = new StringBuilder();
        _ = (status.Enabled, status.Listening) switch
        {
            (false, _) => text.Append("remote access: off, someone ran 'sindri remote off' here (turn it on: sindri remote on)\n"),
            (true, true) => text.Append(CultureInfo.InvariantCulture, $"remote access: on, listening on 127.0.0.1:{status.RemotePort}\n"),
            (true, false) => text.Append(CultureInfo.InvariantCulture, $"remote access: on, but 127.0.0.1:{status.RemotePort} is closed: {status.ClosedReason ?? NoReason(status)}\n"),
        };
        if (status.Enabled)
        {
            _ = text.Append("a tunnel from another machine:  ").Append(status.Tunnel).Append('\n')
                .Append("then the address there:         ").Append(status.Url).Append('\n');
        }

        if (status.Sleep is { } sleep)
        {
            _ = text.Append(SleepLine(sleep)).Append('\n');
        }

        if (status.WrongCodesRefused is { } wrong)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"wrong pair codes turned away past the limit since Sindri started: {wrong} (if that wasn't you, something is guessing; close the port: sindri remote off)\n");
        }

        if (status.Devices.Count == 0)
        {
            return text.Append("no paired devices (pair one: sindri remote pair)\n").ToString();
        }

        foreach (var device in status.Devices)
        {
            DeviceLine(text, device, fence);
        }

        return text.ToString();
    }

    private static string NoReason(RemoteStatusResponse status) => string.Equals(status.ClosedCode, SindriErrors.RemoteOpening.Code, StringComparison.Ordinal)
        ? "the port is still opening (run this again)"
        : "no reason is known (run 'sindri doctor')";

    private static string SleepLine(string sleep) => sleep switch
    {
        "kept-awake" => "sleep: kept from idle sleep while it is on power (closing the lid still puts it to sleep)",
        "switched-off" => "sleep: it may sleep when idle, because 'remote.stayAwake' is false (keep it awake: sindri profile set remote.stayAwake true)",
        "on-battery" => "sleep: it may sleep when idle, because it is on battery (or the power source can't be read)",
        "not-held" => "sleep: it may sleep when idle, because nothing is holding it awake right now (Sindri asks again every 30 seconds)",
        _ => "sleep: it may sleep when idle, because this system has no caffeinate or systemd-inhibit",
    };

    private static void DeviceLine(StringBuilder text, RemoteDeviceView device, bool fence) =>
        _ = text.Append(device.Id.Value).Append("  ").Append(Name(device.Name, fence)).Append("  paired ").Append(At(device.PairedAt))
            .Append(device.PairedBy is { } by ? "  let in by " + SafeText.Line(SafeText.Escape(by), 80) : string.Empty)
            .Append(device.LastSeenAt is { } seen ? "  last seen " + At(seen) : "  never seen")
            .Append(device.RevokedAt is { } revoked ? "  revoked " + At(revoked)
                : "  ends " + At(device.ExpiresAt) + " unless used" + NotificationsWord(device.Notifications)).Append('\n');

    private static string NotificationsWord(bool on) => on ? "  notifications on" : "  notifications off";

    internal static string PairText(MintPairCodeResponse minted)
    {
        ArgumentNullException.ThrowIfNull(minted);
        return new StringBuilder()
            .Append("pair code: ").Append(minted.Code).Append('\n')
            .Append("it pairs one device and stops working at ").Append(At(minted.ExpiresAt)).Append(" (5 minutes)\n")
            .Append("1. on the other machine, run:  ").Append(minted.Tunnel).Append('\n')
            .Append("2. open there:                 ").Append(minted.Url).Append('\n')
            .Append("3. type the code\n").ToString();
    }

    internal static string RevokedText(RevokeDeviceResponse revoked, bool fence)
    {
        ArgumentNullException.ThrowIfNull(revoked);
        return string.Create(CultureInfo.InvariantCulture, $"{revoked.Device.Id.Value} {Name(revoked.Device.Name, fence)} revoked; {revoked.Closed} open connection(s) ended\n")
            + "it can still sign in to this computer over ssh and pair again. If it's lost, also take its key out of ~/.ssh/authorized_keys on this computer (a phone's line ends in sindri-phone:), or change your password if it signed in with one.\n";
    }

    private static string At(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    // why: the name was typed on the device; escaped always, fenced for a reader that may be an agent
    private static string Name(string name, bool fence)
    {
        var safe = SafeText.Line(SafeText.Escape(name), 64);
        return fence ? UntrustedFence.Wrap("device", author: null, safe) : safe;
    }

    private async Task<int> Show<T>(Result<ApiAnswer<T>> answer, bool json, Func<T, string> render, Func<T, int>? exit = null)
    {
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        var code = exit?.Invoke(answer.Value.Value) ?? 0;
        return json ? await output.Raw(answer.Value.Body, code).ConfigureAwait(false) : await output.Text(render(answer.Value.Value), code).ConfigureAwait(false);
    }
}

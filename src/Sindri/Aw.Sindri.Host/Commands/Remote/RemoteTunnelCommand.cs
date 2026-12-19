using System.Globalization;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Features.ConnectRemoteHost;
using Aw.Sindri.Features.DisconnectRemoteHost;
using Aw.Sindri.Features.ListRemoteHosts;

namespace Aw.Sindri.Host.Commands.Remote;

/// <summary>
/// 'sindri remote connect|list|disconnect' (Ph11, REQ-23), in process: no control plane on this machine is needed or started. connect and disconnect are for
/// the person at the keyboard: a session Sindri launched or started is refused (SND-AUTH-002), whatever it can read. A client machine may never run 'serve',
/// so the per-start human token is not asked for here.
/// </summary>
internal sealed class RemoteTunnelCommand(IServiceProvider services, Output output, AgentSession session, TextReader stdin)
{
    internal const string ConnectUsage = "remote connect <ssh host> [--json] [--exit-on-stdin-close] [--no-pair]";
    internal const string ListUsage = "remote list [--json]";
    internal const string DisconnectUsage = "remote disconnect <ssh host> [--forget] [--json]";

    private static readonly string[] _connectFlags = ["--json", "--exit-on-stdin-close", "--no-pair"];
    private static readonly string[] _disconnectFlags = ["--json", "--forget"];

    /// <summary>Whether the command line is one of the three verbs (the host side's 'remote on|off|status|pair|revoke' are another command's).</summary>
    /// <param name="args">The command line.</param>
    /// <returns>True for connect, list and disconnect.</returns>
    internal static bool Handles(string[] args) => args is ["remote", "connect" or "list" or "disconnect", ..];

    internal Task<int> Run(string[] args, CancellationToken ct) => args switch
    {
        ["connect", .. var rest] when One(rest, _connectFlags) is { } host => Refused("remote connect") is { } no ? no : Connect(host, rest, ct),
        ["disconnect", .. var rest] when One(rest, _disconnectFlags) is { } host => Refused("remote disconnect") is { } no ? no : Disconnect(host, rest, ct),
        ["list"] => List(json: false, ct),
        ["list", "--json"] => List(json: true, ct),
        _ => output.Error(SindriErrors.InvalidInput.With($"usage: sindri {ConnectUsage} | sindri {ListUsage} | sindri {DisconnectUsage}")),
    };

    // The one word that is not a flag; null when there is none, more than one, or a flag the verb doesn't take.
    private static string? One(string[] rest, string[] flags)
    {
        var words = rest.Where(r => !flags.Contains(r, StringComparer.Ordinal)).ToList();
        return words is [var host] && !host.StartsWith("--", StringComparison.Ordinal) && rest.Distinct(StringComparer.Ordinal).Count() == rest.Length ? host : null;
    }

    private Task<int>? Refused(string verb)
    {
        var reason = session.Launch is not null ? "a session Sindri launched (AW_SINDRI_LAUNCH is set)" : session.OneOff ? "a one-off session Sindri started (AW_SINDRI_ONEOFF is set)" : null;
        return reason is null ? null : output.Error(SindriErrors.AuthRefused.With($"{verb} is for the person at the keyboard, and this is {reason} (fix: run it from your own terminal)"));
    }

    private async Task<int> Connect(string host, string[] flags, CancellationToken ct)
    {
        var json = flags.Contains("--json", StringComparer.Ordinal);
        services.GetRequiredService<TunnelWatcherSwitch>().To = status => json ? output.Json(status, 0) : output.Text(TunnelText.Line(status), 0);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var closed = flags.Contains("--exit-on-stdin-close", StringComparer.Ordinal) ? StopWhenClosed(stop) : Task.CompletedTask;
        var ended = await services.GetRequiredService<IService<ConnectRemoteHostRequest, ConnectRemoteHostResponse>>()
            .Handle(new ConnectRemoteHostRequest(host, Environment.MachineName, Pair: !flags.Contains("--no-pair", StringComparer.Ordinal)), stop.Token).ConfigureAwait(false);
        await stop.CancelAsync().ConfigureAwait(false);
        _ = closed;   // it ends with the process: a read of a terminal can't be cancelled
        if (ended.IsError)
        {
            return await output.Error(ended.Error).ConfigureAwait(false);
        }

        return ended.Value.Phase == TunnelPhase.NeedsYou ? 1 : 0;
    }

    // The app starts 'remote connect' with a pipe on stdin and never writes to it: the pipe closing means the app is gone, however it went.
    private async Task StopWhenClosed(CancellationTokenSource stop)
    {
        try
        {
            while (await stdin.ReadLineAsync(stop.Token).ConfigureAwait(false) is not null)
            {
            }

            await stop.CancelAsync().ConfigureAwait(false);
        }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or IOException)
        {
            // the connect ended first
        }
    }

    private async Task<int> List(bool json, CancellationToken ct)
    {
        var listed = await services.GetRequiredService<IService<ListRemoteHostsRequest, ListRemoteHostsResponse>>().Handle(new ListRemoteHostsRequest(), ct).ConfigureAwait(false);
        if (listed.IsError)
        {
            return await output.Error(listed.Error).ConfigureAwait(false);
        }

        return json ? await output.Json(listed.Value, 0).ConfigureAwait(false) : await output.Text(TunnelText.List(listed.Value), 0).ConfigureAwait(false);
    }

    private async Task<int> Disconnect(string host, string[] flags, CancellationToken ct)
    {
        var request = new DisconnectRemoteHostRequest(host, flags.Contains("--forget", StringComparer.Ordinal));
        var done = await services.GetRequiredService<IService<DisconnectRemoteHostRequest, DisconnectRemoteHostResponse>>().Handle(request, ct).ConfigureAwait(false);
        if (done.IsError)
        {
            return await output.Error(done.Error).ConfigureAwait(false);
        }

        return flags.Contains("--json", StringComparer.Ordinal)
            ? await output.Json(done.Value, 0).ConfigureAwait(false)
            : await output.Text(string.Create(CultureInfo.InvariantCulture, $"{TunnelText.Done(done.Value)}\n"), 0).ConfigureAwait(false);
    }
}

using Aw.Kernel.Services;
using Aw.Kernel;
using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Core;
using Aw.Sindri.Features.ConnectRemoteHost;
using Aw.Sindri.Features.DisconnectRemoteHost;
using Aw.Sindri.Features.ListRemoteHosts;

namespace Aw.Sindri.Host.Commands;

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

    internal Task<int> Run(string[] args, CancellationToken ct) => args switch
    {
        ["connect", .. var rest] when One(rest, _connectFlags) is { } host => Refused("remote connect") is { } no ? output.Error(no) : Connect(host, rest, ct),
        ["disconnect", .. var rest] when One(rest, _disconnectFlags) is { } host => Refused("remote disconnect") is { } no ? output.Error(no) : Disconnect(host, rest, ct),
        ["list"] => List(json: false, ct),
        ["list", "--json"] => List(json: true, ct),
        _ => output.Error(SindriErrors.InvalidInput.With($"usage: sindri {ConnectUsage} | sindri {ListUsage} | sindri {DisconnectUsage}")),
    };

    // The one word that is not a flag; null when there is none, more than one, or a flag the verb doesn't take.
    private static string? One(string[] rest, string[] flags)
    {
        var words = rest.Where(r => !flags.Contains(r, StringComparer.Ordinal)).ToList();
        return words is [var host] && !host.StartsWith("--", StringComparison.Ordinal) ? host : null;
    }

    private Error? Refused(string verb)
    {
        var reason = session.Launch is not null ? "a session Sindri launched (AW_SINDRI_LAUNCH is set)" : session.OneOff ? "a one-off session Sindri started (AW_SINDRI_ONEOFF is set)" : null;
        return reason is null ? null : SindriErrors.AuthRefused.With($"{verb} is for the person at the keyboard, and this is {reason} (fix: run it from your own terminal)");
    }

    private async Task<int> Connect(string host, string[] flags, CancellationToken ct)
    {
        var json = flags.Contains("--json", StringComparer.Ordinal);
        services.GetRequiredService<RemoteLink.TunnelWatcherSwitch>().To = status => !TunnelText.Printed(status, json) ? Task.CompletedTask
            : json ? output.Json(status, 0) : output.Text(TunnelText.Line(status), 0);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
#pragma warning disable CA2025 // why: a read of a terminal can't be cancelled, so this task may outlive 'stop'; it takes a disposed 'stop' as the end
        var closed = flags.Contains("--exit-on-stdin-close", StringComparer.Ordinal) ? StopWhenClosed(stop) : Task.CompletedTask;
#pragma warning restore CA2025
        var ended = await services.GetRequiredService<IService<ConnectRemoteHostRequest, ConnectRemoteHostResponse>>()
            .Handle(new ConnectRemoteHostRequest(host, Environment.MachineName, Pair: !flags.Contains("--no-pair", StringComparer.Ordinal)), stop.Token).ConfigureAwait(false);
        await stop.CancelAsync().ConfigureAwait(false);
        _ = closed;   // it ends with the process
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
            : await output.Text(TunnelText.Done(done.Value) + "\n", 0).ConfigureAwait(false);
    }
}

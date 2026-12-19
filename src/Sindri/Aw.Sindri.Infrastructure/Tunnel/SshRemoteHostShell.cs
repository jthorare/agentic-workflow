using System.Globalization;
using System.Text;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Tunnel;

/// <summary>
/// The person's own ssh, started as an argv array from <see cref="SshArgv"/>. It reads their config, agent and known_hosts as any ssh they run does; this class
/// adds '-F' only when <see cref="TunnelSettings.SshConfig"/> names another config. ssh exits 255 for its own failures, 127 when the host's shell has no 'sindri'.
/// </summary>
internal sealed class SshRemoteHostShell(IToolRunner runner, IProcessProbe probe, TunnelSettings settings) : IRemoteHostShell
{
    private const string Ssh = "ssh";
    private const int SshFailed = 255;
    private const int NotFound = 127;

    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(TunnelJsonContext.Default);
    private static readonly TimeSpan _resolveWithin = TimeSpan.FromSeconds(10);

    /// <inheritdoc />
    public async ValueTask<Result<SshResolved>> Resolve(SshHost host, CancellationToken cancellationToken)
    {
        var run = await Run(SshArgv.Resolve(host, settings.SshConfig), _resolveWithin, cancellationToken).ConfigureAwait(false);
        if (Unstarted(run, host) is { } unstarted)
        {
            return unstarted;
        }

        return run.ExitCode == 0 && SshResolved.Parse(run.Output) is { } resolved
            ? resolved
            : SindriErrors.SshUnreachable.With($"ssh can't make sense of '{host}': {Last(run.Error)} (fix: check the host in your ssh config)");
    }

    /// <inheritdoc />
    public async ValueTask<Result<HostRemoteState>> Status(SshHost host, CancellationToken cancellationToken)
    {
        var run = await Run(SshArgv.Command(host, settings.SshConfig, SshArgv.StatusCommand), TunnelRules.CommandWithin, cancellationToken).ConfigureAwait(false);
        if (Failed(run, host) is { } failed)
        {
            return failed;
        }

        var state = AwJson.Deserialize<HostStatusWire>(Encoding.UTF8.GetBytes(run.Output), _json);
        return state.IsError
            ? Unreadable(host, "remote status", run)
            : new HostRemoteState(state.Value.Enabled == true, state.Value.Running, state.Value.Listening, state.Value.RemotePort, state.Value.InstallId);
    }

    /// <inheritdoc />
    public async ValueTask<Result<PairCode>> Pair(SshHost host, CancellationToken cancellationToken)
    {
        var run = await Run(SshArgv.Command(host, settings.SshConfig, SshArgv.PairCommand), TunnelRules.CommandWithin, cancellationToken).ConfigureAwait(false);
        if (Failed(run, host) is { } failed)
        {
            return failed;
        }

        var code = AwJson.Deserialize<PairCodeWire>(Encoding.UTF8.GetBytes(run.Output), _json);
        return code.IsError || run.ExitCode != 0 ? Unreadable(host, "remote pair", run) : new PairCode(code.Value.Code);
    }

    /// <inheritdoc />
    public Result<ITunnelProcess> Open(SshHost host, TunnelPorts ports)
    {
#pragma warning disable CA2000 // the caller owns the tunnel process and disposes it
        var child = SshTunnelProcess.Start(ChildEnvironment.Start(Ssh, SshArgv.Tunnel(host, settings.SshConfig, ports)), pid => probe.Facts(pid).StartedAt);
        return child is null ? Missing() : child;
#pragma warning restore CA2000
    }

    private Task<ToolRun> Run(IReadOnlyList<string> arguments, TimeSpan within, CancellationToken cancellationToken) =>
        Task.Run(() => runner.Run(Ssh, arguments, within, options: null, cancellationToken), cancellationToken);

    private static Error? Unstarted(ToolRun run, SshHost host) => run.Outcome switch
    {
        ToolOutcome.Missing => Missing(),
        ToolOutcome.TimedOut => SindriErrors.SshUnreachable.With($"ssh to {host} didn't finish in time (fix: check 'ssh {host}' in a terminal)"),
        ToolOutcome.Cancelled => throw new OperationCanceledException(),
        ToolOutcome.Exited => null,
        _ => null,
    };

    private static Error? Failed(ToolRun run, SshHost host)
    {
        if (Unstarted(run, host) is { } unstarted)
        {
            return unstarted;
        }

        return run.ExitCode switch
        {
            SshFailed => TunnelRules.SshFailure(host, run.Error),
            NotFound => SindriErrors.RemoteSindriMissing.With($"{host} has no 'sindri' command (fix: install Sindri there, './setup.sh' in its agentic-workflow checkout; Sindri never installs it from here)"),
            _ => null,
        };
    }

    private static Error Missing() => SindriErrors.SshMissing.With("this machine has no 'ssh' on PATH (fix: install the OpenSSH client)");

    // The host's Sindri ran and said something else: its own error line when it printed one (an older build without 'remote', a refusal), else the shape problem.
    private static Error Unreadable(SshHost host, string verb, ToolRun run) => SindriErrors.RemoteAnswerUnreadable.With(
        $"'sindri {verb} --json' on {host} exited {run.ExitCode.ToString(CultureInfo.InvariantCulture)} and said: {Last(run.Error.Length > 0 ? run.Error : run.Output)} (fix: update Sindri on {host} to this build)");

    private static string Last(string text)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return lines.Length == 0 ? "nothing" : lines[^1];
    }
}

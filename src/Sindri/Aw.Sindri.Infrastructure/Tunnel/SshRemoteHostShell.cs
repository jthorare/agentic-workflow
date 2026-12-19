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

        var state = Parse<HostStatusWire>(run.Output);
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

        var code = Parse<PairCodeWire>(run.Output);
        return code.IsError || run.ExitCode != 0 ? Unreadable(host, "remote pair", run) : new PairCode(code.Value.Code);
    }

    /// <inheritdoc />
    public Result<ITunnelProcess> Open(SshHost host, TunnelPorts ports)
    {
#pragma warning disable CA2000 // the caller owns the tunnel process and disposes it
        var child = SshTunnelProcess.Start(ChildEnvironment.Start(Ssh, SshArgv.Tunnel(host, settings.SshConfig, ports)), pid => probe.Facts(pid).StartedAt);
        if (child is null)
        {
            return Missing();
        }

        if (child.IsError)
        {
            return child.Error;
        }

        return child.Value;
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

    // The host's shell may print a banner before the JSON (an rc file): the answer is the last line that starts with '{'. A host that prints its JSON over
    // several lines is read whole.
    private static Result<T> Parse<T>(string output)
        where T : class
    {
        var line = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault(static l => l.StartsWith('{'));
        var last = line is null ? null : AwJson.Deserialize<T>(Encoding.UTF8.GetBytes(line), _json);
        return last is { IsSuccess: true } ? last : AwJson.Deserialize<T>(Encoding.UTF8.GetBytes(output), _json);
    }

    // The host's Sindri ran and said something else: its own error line when it printed one (an older build without 'remote', a refusal), else the shape problem.
    // The pair call never quotes stdout: that is where a pair code would be. Every quoted line is cleaned of control characters and cut.
    // why: what the host wrote on stdout is never shown or stored (a pair answer holds the code); only its stderr, cleaned and cut
    private static Error Unreadable(SshHost host, string verb, ToolRun run)
    {
        var said = Last(run.Error, "nothing on stderr");
        return SindriErrors.RemoteAnswerUnreadable.With($"'sindri {verb} --json' on {host} exited {run.ExitCode.ToString(CultureInfo.InvariantCulture)} and said: {said} (fix: update Sindri on {host} to this build)");
    }

    private static string Last(string text, string none = "nothing")
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return lines.Length == 0 ? none : TunnelRules.Clean(lines[^1]);
    }
}

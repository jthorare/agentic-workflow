using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Tunnel;

/// <summary>'ssh -G', started as a list of arguments. It reads the person's own config, or the file <see cref="TunnelSettings.SshConfig"/> names.</summary>
internal sealed class SshResolver(IToolRunner runner, TunnelSettings settings) : ISshResolver
{
    private static readonly TimeSpan _within = TimeSpan.FromSeconds(10);

    /// <inheritdoc />
    public async ValueTask<Result<SshResolved>> Resolve(SshHost host, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(host);
        IReadOnlyList<string> arguments = [.. settings.SshConfig is { } config ? (string[])["-F", config] : [], "-o", "BatchMode=yes", "-o", "RemoteCommand=none", "-G", "--", host.Value];
        var run = await Task.Run(() => runner.Run("ssh", arguments, _within, options: null, cancellationToken), cancellationToken).ConfigureAwait(false);
        return run.Outcome switch
        {
            ToolOutcome.Missing => SindriErrors.SshMissing.With("this machine has no 'ssh' on PATH (fix: install the OpenSSH client)"),
            ToolOutcome.Cancelled => throw new OperationCanceledException(),
            ToolOutcome.Exited when run.ExitCode == 0 && SshResolved.Parse(run.Output) is { } resolved => resolved,
            ToolOutcome.TimedOut or ToolOutcome.Exited => Unreadable(host, run),
            _ => Unreadable(host, run),
        };
    }

    private static Error Unreadable(SshHost host, ToolRun run) =>
        SindriErrors.SshUnreachable.With($"ssh can't make sense of '{host}': {Said(run.Error)} (fix: check the host in your ssh config)");

    // ssh's last line, with no control character and at most 300 characters.
    private static string Said(string stderr)
    {
        var last = stderr.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? "ssh gave no reason";
        var clean = string.Concat(last.Where(static c => !char.IsControl(c)));
        return clean.Length <= 300 ? clean : clean[..300];
    }
}

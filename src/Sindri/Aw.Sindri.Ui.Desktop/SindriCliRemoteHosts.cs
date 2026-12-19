using System.ComponentModel;
using System.Diagnostics;
using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Desktop;

/// <summary>
/// The desktop adapter of <see cref="IRemoteHosts"/> over the 'sindri' binary the app also starts Sindri with (<see cref="SindriStarter.Executable"/>):
/// one 'sindri remote connect' keeper per host this app connected, its stdin held open; <see cref="Dispose"/> closes every one, which stops its ssh.
/// It never kills a process by name or pattern, only its own child objects. A keeper started from a terminal shows up through <see cref="List"/>.
/// </summary>
internal sealed class SindriCliRemoteHosts : IRemoteHosts, IDisposable
{
    private static readonly TimeSpan _commandWait = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan _stopWait = TimeSpan.FromSeconds(10);

    private readonly Func<string?> _executable;
    private readonly Func<ProcessStartInfo, Process?> _start;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, RemoteKeeper> _keepers = new(StringComparer.Ordinal);

    /// <summary>The adapter.</summary>
    /// <param name="executable">Finds the 'sindri' program now, or null when none is installed.</param>
    /// <param name="start">Starts a process (Process.Start unless a test swaps it).</param>
    internal SindriCliRemoteHosts(Func<string?> executable, Func<ProcessStartInfo, Process?>? start = null)
    {
        _executable = executable;
        _start = start ?? (static info => Process.Start(info));
    }

    public event EventHandler<RemoteHostChangedEventArgs>? Changed;

    public async ValueTask<Result<RemoteHostList>> List(CancellationToken cancellationToken)
    {
        var ran = await Run(RemoteCommands.List(), cancellationToken).ConfigureAwait(false);
        if (ran.IsError)
        {
            return ran.Error;
        }

        if (ran.Value.ExitCode != 0 || RemoteHostWire.ParseList(ran.Value.Output) is not { } list)
        {
            return Refused(ran.Value);
        }

        return list;
    }

    public async ValueTask<Result<RemoteHostRow>> Connect(string host, CancellationToken cancellationToken)
    {
        if (!RemoteHostName.IsValid(host))
        {
            return new Error(RemoteCommands.InvalidHost, ErrorKind.Invalid, "That can't be an ssh host.");
        }

        RemoteKeeper keeper;
        lock (_gate)
        {
            if (_keepers.TryGetValue(host, out var running))
            {
                return running.Last;
            }

            if (_executable() is not { } executable)
            {
                return new Error(RemoteCommands.StartFailure, ErrorKind.Unavailable, "sindri isn't installed beside the app");
            }

            var started = RemoteKeeper.Start(_start, executable, host, Raise, Forget);
            if (started.IsError)
            {
                return started.Error;
            }

            keeper = started.Value;
            _keepers[host] = keeper;
        }

        return await keeper.First.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<Result<Unit>> Disconnect(string host, bool forget, CancellationToken cancellationToken)
    {
        if (!RemoteHostName.IsValid(host))
        {
            return new Error(RemoteCommands.InvalidHost, ErrorKind.Invalid, "That can't be an ssh host.");
        }

        RemoteKeeper? own;
        lock (_gate)
        {
            _ = _keepers.TryGetValue(host, out own);
        }

        if (own is not null)
        {
            own.Dispose();   // closes its stdin: the keeper stops its ssh and ends
            _ = await Task.WhenAny(own.Done, Task.Delay(_stopWait, cancellationToken)).ConfigureAwait(false);
            if (!forget)
            {
                return Unit.Value;
            }
        }

        var ran = await Run(RemoteCommands.Disconnect(host, forget), cancellationToken).ConfigureAwait(false);
        if (ran.IsError)
        {
            return ran.Error;
        }

        return ran.Value.ExitCode == 0 ? Unit.Value : Refused(ran.Value);
    }

    /// <summary>Closes every keeper's stdin (the app is ending): each stops its ssh. Nothing is killed.</summary>
    public void Dispose()
    {
        RemoteKeeper[] all;
        lock (_gate)
        {
            all = [.. _keepers.Values];
        }

        foreach (var keeper in all)
        {
            keeper.Dispose();
        }
    }

    private void Raise(RemoteHostRow row) => Changed?.Invoke(this, new RemoteHostChangedEventArgs(row));

    private void Forget(RemoteKeeper keeper)
    {
        lock (_gate)
        {
            foreach (var host in _keepers.Where(e => ReferenceEquals(e.Value, keeper)).Select(static e => e.Key).ToList())
            {
                _ = _keepers.Remove(host);
            }
        }
    }

    private static Error Refused(CommandRun run)
    {
        var line = RemoteCommands.FirstLine(run.Error.Length > 0 ? run.Error : run.Output);
        return new Error(RemoteCommands.CodeOf(line), ErrorKind.Unavailable, line.Length > 0 ? line : "sindri remote ended (exit " + run.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")");
    }

    // Runs one short command to its end (the program is found now, the wait is bounded) and returns what it printed.
    private async ValueTask<Result<CommandRun>> Run(string[] arguments, CancellationToken cancellationToken)
    {
        if (_executable() is not { } executable)
        {
            return new Error(RemoteCommands.StartFailure, ErrorKind.Unavailable, "sindri isn't installed beside the app");
        }

        using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        wait.CancelAfter(_commandWait);
        try
        {
            using var process = _start(RemoteCommands.Info(executable, arguments, holdInput: false));
            if (process is null)
            {
                return new Error(RemoteCommands.StartFailure, ErrorKind.Unavailable, "sindri didn't start");
            }

            var output = process.StandardOutput.ReadToEndAsync(wait.Token);
            var error = process.StandardError.ReadToEndAsync(wait.Token);
            await process.WaitForExitAsync(wait.Token).ConfigureAwait(false);
            return new CommandRun(process.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            return new Error(RemoteCommands.StartFailure, ErrorKind.Unavailable, "sindri remote didn't answer in time");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        {
            return new Error(RemoteCommands.StartFailure, ErrorKind.Unavailable, e.Message);
        }
    }

    private sealed record CommandRun(int ExitCode, string Output, string Error);
}

using System.ComponentModel;
using System.Diagnostics;
using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Desktop;

/// <summary>
/// One 'sindri remote connect --json --exit-on-stdin-close' child this app started: it holds the child's stdin open (closing it is the stop; the app never writes),
/// reads its state lines and reports each. It never kills the child: only its own object closes the pipe.
/// </summary>
internal sealed class RemoteKeeper : IDisposable
{
    private readonly Process _process;
    private readonly string _host;
    private readonly Action<RemoteHostRow> _changed;
    private readonly Action<RemoteKeeper> _ended;
    private readonly TaskCompletionSource<Result<RemoteHostRow>> _first = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private RemoteHostRow _last;

    private RemoteKeeper(Process process, string host, Action<RemoteHostRow> changed, Action<RemoteKeeper> ended)
    {
        (_process, _host, _changed, _ended) = (process, host, changed, ended);
        _last = new RemoteHostRow(host, RemoteHostPhase.Connecting);
        Done = Pump();
    }

    /// <summary>Gets the host's state at the keeper's last line.</summary>
    internal RemoteHostRow Last => Volatile.Read(ref _last);

    /// <summary>Gets the first state other than connecting, or why the keeper ended before one.</summary>
    internal Task<Result<RemoteHostRow>> First => _first.Task;

    /// <summary>Gets a task that completes when the child has ended and its last state was reported.</summary>
    internal Task Done { get; }

    /// <summary>Starts a keeper.</summary>
    /// <param name="start">Starts a process (Process.Start unless a test swaps it).</param>
    /// <param name="executable">The 'sindri' program.</param>
    /// <param name="host">A valid ssh host.</param>
    /// <param name="changed">Called for each state line, on a thread of the pool.</param>
    /// <param name="ended">Called once when the child has ended.</param>
    /// <returns>The keeper, or why the program didn't start.</returns>
    internal static Result<RemoteKeeper> Start(Func<ProcessStartInfo, Process?> start, string executable, string host, Action<RemoteHostRow> changed, Action<RemoteKeeper> ended)
    {
        try
        {
#pragma warning disable CA2000 // the keeper owns the process: Dispose closes its pipe, and the pump disposes it once it ended
            var process = start(RemoteCommands.Info(executable, RemoteCommands.Connect(host), holdInput: true));
#pragma warning restore CA2000
            return process is null
                ? new Error(RemoteCommands.StartFailure, ErrorKind.Unavailable, "sindri didn't start")
                : new RemoteKeeper(process, host, changed, ended);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        {
            return new Error(RemoteCommands.StartFailure, ErrorKind.Unavailable, e.Message);
        }
    }

    /// <summary>Closes the child's stdin, which stops its ssh and ends it.</summary>
    public void Dispose()
    {
        try
        {
            _process.StandardInput.Close();
        }
        catch (Exception e) when (e is IOException or InvalidOperationException)
        {
            // already ended
        }
    }

    private async Task Pump()
    {
        var stderr = _process.StandardError.ReadToEndAsync();
        try
        {
            while (await _process.StandardOutput.ReadLineAsync().ConfigureAwait(false) is { } line)
            {
                if (RemoteHostWire.ParseStatusLine(line) is { } row && string.Equals(row.Host, _host, StringComparison.Ordinal))
                {
                    Report(row);
                }
            }
        }
        catch (IOException)
        {
            // the pipe broke: the child ended
        }

        await _process.WaitForExitAsync().ConfigureAwait(false);
        var code = _process.ExitCode;
        var refusal = RemoteCommands.FirstLine(await stderr.ConfigureAwait(false));
        _process.Dispose();
        Finish(code, refusal);
        _ended(this);
    }

    private void Report(RemoteHostRow row)
    {
        Volatile.Write(ref _last, row);
        _changed(row);
        if (row.Phase != RemoteHostPhase.Connecting)
        {
            _ = _first.TrySetResult(row);
        }
    }

    // The child ended. Needs you (exit 1) stays on screen as it is; anything else is Disconnected, and a refusal before any state is the connect's error.
    private void Finish(int exitCode, string refusal)
    {
        if (!_first.Task.IsCompleted && exitCode != 1)
        {
            var line = refusal.Length > 0 ? refusal : "sindri remote connect ended (exit " + exitCode.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";
            _ = _first.TrySetResult(new Error(RemoteCommands.CodeOf(line), ErrorKind.Unavailable, line));
        }

        if (Last.Phase != RemoteHostPhase.NeedsYou)
        {
            Report(new RemoteHostRow(_host, RemoteHostPhase.Disconnected, Last.Target, paired: Last.Paired));
        }

        _ = _first.TrySetResult(Last);
    }
}

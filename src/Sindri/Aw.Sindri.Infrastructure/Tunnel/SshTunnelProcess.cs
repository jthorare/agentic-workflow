using System.Diagnostics;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Infrastructure.Locks;

namespace Aw.Sindri.Infrastructure.Tunnel;

/// <summary>
/// One 'ssh -N -L' child. stdin is closed and stdout dropped; stderr is kept (its last 2 KB) because it is ssh's own reason when it exits. Disposing sends
/// SIGTERM to this child only, waits, and kills it if it is still there after <see cref="Grace"/>.
/// </summary>
internal sealed class SshTunnelProcess : ITunnelProcess
{
    internal static readonly TimeSpan Grace = TimeSpan.FromSeconds(3);

    private const int Kept = 2048;
    private const int Terminate = 15;

    private readonly Process _process;
    private readonly StringBuilder _said = new();
    private int _disposed;

    private SshTunnelProcess(Process process, ProcessMark mark)
    {
        _process = process;
        Mark = mark;
        process.ErrorDataReceived += (_, line) => Keep(line.Data);
        process.OutputDataReceived += static (_, _) => { };
        process.BeginErrorReadLine();
        process.BeginOutputReadLine();
        Exited = process.WaitForExitAsync(CancellationToken.None);
    }

    /// <inheritdoc />
    public ProcessMark Mark { get; }

    /// <inheritdoc />
    public Task Exited { get; }

    /// <summary>Starts the child.</summary>
    /// <param name="start">How to start it (from <see cref="Processes.ChildEnvironment"/>).</param>
    /// <param name="startedAt">Reads a pid's start time as the record keeps it.</param>
    /// <returns>The running child; null when the program can't be started; SND-REMOTE-017 when the child's start time can't be read (its mark would be useless, so it is ended at once).</returns>
    internal static Result<SshTunnelProcess>? Start(ProcessStartInfo start, Func<int, DateTimeOffset?> startedAt)
    {
        start.RedirectStandardError = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardInput = true;
        try
        {
            var process = Process.Start(start);
            if (process is null)
            {
                return null;
            }

            process.StandardInput.Close();
            return startedAt(process.Id) is { } began
                ? new SshTunnelProcess(process, new ProcessMark(process.Id, began))
                : Unmarked(process);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return null;
        }
    }

    // Nobody could end this ssh after a kill -9 of the keeper without its start time: end it now, with its own Process object.
    private static Error Unmarked(Process process)
    {
        try
        {
            process.Kill();
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // it exited already
        }
        finally
        {
            process.Dispose();
        }

        return SindriErrors.TunnelFailed.With("couldn't read the start time of the ssh that was started, so it was ended again (fix: connect again; if it repeats, check that this machine lets Sindri read process start times)");
    }

    /// <inheritdoc />
    public string Said()
    {
        lock (_said)
        {
            return _said.ToString();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        try
        {
            if (!_process.HasExited)
            {
                Ask();
                var gone = await Task.WhenAny(Exited, Task.Delay(Grace)).ConfigureAwait(false);
                if (gone != Exited)
                {
                    _process.Kill();
                    await Exited.ConfigureAwait(false);
                }
            }
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // it exited between the check and the signal
        }
        finally
        {
            _process.Dispose();
        }
    }

    private void Ask()
    {
        if (OperatingSystem.IsWindows())
        {
            _process.Kill();
        }
        else
        {
            _ = Libc.Signal(_process.Id, Terminate);
        }
    }

    private void Keep(string? line)
    {
        if (line is null)
        {
            return;
        }

        lock (_said)
        {
            _ = _said.AppendLine(line);
            if (_said.Length > Kept)
            {
                _ = _said.Remove(0, _said.Length - Kept);
            }
        }
    }
}

using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;

namespace Aw.Hooks.Infrastructure;

/// <summary>
/// Child-process launcher enforcing 'UseShellExecute = false', 'ArgumentList' (never concatenated strings),
/// optional '--' end-of-options separation, and asynchronous stdin piping for payloads past 128 KiB.
/// </summary>
internal sealed class ProcessRunner : IProcessRunner
{
    internal ProcessTreeWatchdog.GroupSignals? Signals { get; init; }

    private const int CouldNotStartCode = 127;
    private const int TimedOutCode = 124;

    public async Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var startInfo = BuildStartInfo(request);

        if (OperatingSystem.IsMacOS() || OperatingSystem.IsLinux())
        {
            return await ProcessTreeWatchdog.Run(startInfo, request, Signals, cancellationToken).ConfigureAwait(false);
        }

        Process process;
        try
        {
            process = Process.Start(startInfo)!; // why: Start returns null only when UseShellExecute reuses a shell process; it is false.
        }
        catch (Win32Exception ex)
        {
            return new ProcessRunResult(CouldNotStartCode, string.Empty, ex.Message, 0, Encoding.UTF8.GetByteCount(ex.Message));
        }

        using (process)
        {
            using var job = ChildJob.Attach(process);
            return await RunStartedAsync(process, request, cancellationToken).ConfigureAwait(false);
        }
    }

    internal static ProcessStartInfo BuildStartInfo(ProcessRunRequest request)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = request.FileName,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        if (!string.IsNullOrEmpty(request.WorkingDirectory))
        {
            startInfo.WorkingDirectory = request.WorkingDirectory;
        }

        foreach (var arg in request.Arguments)
        {
            startInfo.ArgumentList.Add(arg);
        }

        if (request.InsertEndOfOptions)
        {
            startInfo.ArgumentList.Add("--");
            foreach (var pos in request.PositionalArguments)
            {
                startInfo.ArgumentList.Add(pos);
            }
        }

        ApplyEnvironment(startInfo, request.EnvironmentVariables);
        return startInfo;
    }

    private static void ApplyEnvironment(ProcessStartInfo startInfo, IReadOnlyDictionary<string, string?>? overrides)
    {
        if (overrides is null)
        {
            return;
        }

        foreach (var (key, value) in overrides)
        {
            if (value is null)
            {
                _ = startInfo.Environment.Remove(key);
            }
            else
            {
                startInfo.Environment[key] = value;
            }
        }
    }

    private static async Task<ProcessRunResult> RunStartedAsync(
        Process process,
        ProcessRunRequest request,
        CancellationToken cancellationToken)
    {
        using var stopPumping = new CancellationTokenSource();
        var outPump = DrainStreamAsync(process.StandardOutput.BaseStream, stopPumping.Token);
        var errPump = DrainStreamAsync(process.StandardError.BaseStream, stopPumping.Token);
        var stdinPump = WriteStdinAsync(process, request.StdinText);
        var allPumps = Task.WhenAll(outPump, errPump, stdinPump);

        bool timedOut;
        try
        {
            timedOut = await WaitForCompletionAsync(process, request.Timeout, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            KillTree(process);
            await StopAndDrainPumpsAsync(stopPumping, allPumps, TimeSpan.FromMilliseconds(250), CancellationToken.None).ConfigureAwait(false);
            throw;
        }

        var drainLimit = timedOut
            ? TimeSpan.FromMilliseconds(250)
            : (request.Timeout is { } t && t > TimeSpan.Zero && t < TimeSpan.FromSeconds(2) ? t : TimeSpan.FromSeconds(2));
        var drainCt = timedOut ? CancellationToken.None : cancellationToken;
        await StopAndDrainPumpsAsync(stopPumping, allPumps, drainLimit, drainCt).ConfigureAwait(false);

        var outBytes = outPump.IsCompletedSuccessfully ? await outPump.ConfigureAwait(false) : [];
        var errBytes = errPump.IsCompletedSuccessfully ? await errPump.ConfigureAwait(false) : [];
        var exitCode = timedOut ? TimedOutCode : process.ExitCode;
        return new ProcessRunResult(
            exitCode,
            Encoding.UTF8.GetString(outBytes),
            Encoding.UTF8.GetString(errBytes),
            outBytes.LongLength,
            errBytes.LongLength,
            timedOut);
    }

    internal static async Task StopAndDrainPumpsAsync(
        CancellationTokenSource stopPumping,
        Task allPumps,
        TimeSpan limit,
        CancellationToken cancellationToken)
    {
        try
        {
            await allPumps.WaitAsync(limit, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await CancelAndObservePumpsAsync(stopPumping, allPumps).ConfigureAwait(false);
            throw;
        }
        catch (Exception)
        {
            await CancelAndObservePumpsAsync(stopPumping, allPumps).ConfigureAwait(false);
        }
    }

    private static async Task CancelAndObservePumpsAsync(CancellationTokenSource stopPumping, Task allPumps)
    {
        await stopPumping.CancelAsync().ConfigureAwait(false);
        try
        {
            await allPumps.WaitAsync(TimeSpan.FromMilliseconds(250), CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception)
        {
            return;
        }
    }

    internal static async Task<byte[]> DrainStreamAsync(Stream source, CancellationToken stopToken)
    {
        using var buffer = new MemoryStream();
        try
        {
            await source.CopyToAsync(buffer, stopToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Drain limit elapsed; return all bytes already read from the exited child.
        }
        catch (IOException)
        {
            // Stream closed when process exited or was killed.
        }
        catch (ObjectDisposedException)
        {
            // Process disposed after bounded wait on timeout/cancellation.
        }

        return buffer.ToArray();
    }

    private static async Task<bool> WaitForCompletionAsync(Process process, TimeSpan? timeout, CancellationToken ct)
    {
        if (timeout is not { } limit)
        {
            await process.WaitForExitAsync(ct).ConfigureAwait(false);
            return false;
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        linked.CancelAfter(limit);
        try
        {
            await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
            return false;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            KillTree(process);
            return true;
        }
    }

    private static async Task WriteStdinAsync(Process process, string? stdinText)
    {
        try
        {
            if (!string.IsNullOrEmpty(stdinText))
            {
                var bytes = Encoding.UTF8.GetBytes(stdinText);
                await process.StandardInput.BaseStream.WriteAsync(bytes).ConfigureAwait(false);
                await process.StandardInput.BaseStream.FlushAsync().ConfigureAwait(false);
            }

            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // Child exited without reading stdin (issue 5399): ignore broken pipe and preserve child exit code.
        }
        catch (ObjectDisposedException)
        {
            // Child closed before stdin flush completed.
        }
    }

    private static void KillTree(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // Already exited.
        }
        catch (Win32Exception)
        {
            // Permission denied or child already exiting.
        }
    }
}

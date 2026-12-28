using System.Diagnostics;
using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Infrastructure.OpenSsh;

/// <summary>
/// The one ssh that holds the connection, and the folder with its control socket. Only the current user can enter the folder, because whoever reaches the socket can
/// run commands on the computer.
/// </summary>
internal sealed class SshMaster : IAsyncDisposable
{
    private const int Kept = 40;
    private readonly Process _process;
    private readonly DirectoryInfo _folder;
    private readonly TimeProvider _clock;
    private readonly Lock _gate = new();
    private readonly List<string> _said = [];
    private int _forbidden;
    private int _closed;

    private SshMaster(Process process, DirectoryInfo folder, TimeProvider clock)
    {
        (_process, _folder, _clock) = (process, folder, clock);
        process.OutputDataReceived += static (_, _) => { };
        process.ErrorDataReceived += (_, line) => Hear(line.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        Ended = End();
    }

    /// <summary>Gets the path of the control socket. It is there once ssh signed in.</summary>
    internal string Socket => SocketIn(_folder);

    /// <summary>Gets a task that completes with ssh's last words when the connection is gone. It never faults.</summary>
    internal Task<string> Ended { get; }

    /// <summary>Gets the host key the computer showed, as ssh handed it over, or null.</summary>
    internal HostKeyOffer? Offered => File.Exists(KeyIn(_folder)) ? SshTalk.HostKey(File.ReadAllText(KeyIn(_folder))) : null;

    /// <summary>Gets how many forwarded connections the computer forbade so far.</summary>
    internal int Forbidden => Volatile.Read(ref _forbidden);

    /// <summary>Starts ssh.</summary>
    /// <returns>The master, or the reason it can't start.</returns>
    internal static (SshMaster? Master, string? Why) Start(SshEndpoint endpoint, string? configFile, TimeProvider clock, string program)
    {
        // On Linux and macOS this makes a folder with a new random name and mode 0700.
        var folder = Directory.CreateTempSubdirectory("aw-ssh-");
        if (System.Text.Encoding.UTF8.GetByteCount(SocketIn(folder)) > OpenSshLimits.SocketPath)
        {
            folder.Delete();
            return (null, "the path of the temp folder is too long for an ssh control socket. Set TMPDIR to a shorter one");
        }

        if (!SshArguments.Quotable(folder.FullName))
        {
            folder.Delete();
            return (null, "the path of the temp folder has a quote or a backslash in it. Set TMPDIR to another one");
        }

        if (SshChild.Start(SshArguments.Master(endpoint, configFile, SocketIn(folder), KeyIn(folder)), program) is { } process)
        {
            return (new SshMaster(process, folder, clock), null);
        }

        folder.Delete();
        return (null, "this computer has no 'ssh' program");
    }

    /// <summary>Waits until ssh signed in, or ended.</summary>
    /// <returns>True when the connection is up.</returns>
    internal async ValueTask<bool> Up(CancellationToken cancellationToken)
    {
        while (!Ended.IsCompleted)
        {
            if (File.Exists(Socket))
            {
                return true;
            }

            _ = await Task.WhenAny(Ended, Task.Delay(OpenSshLimits.Look, _clock, cancellationToken)).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
        }

        return false;
    }

    /// <summary>Why the connect failed.</summary>
    internal SshOpenFailure Failure(string host)
    {
        lock (_gate)
        {
            return SshTalk.Failure([.. _said], host, Offered);
        }
    }

    /// <summary>Asks ssh to close the connection, and ends that one process when it doesn't.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0)
        {
            return;
        }

        if (!Ended.IsCompleted && File.Exists(Socket))
        {
            using var late = new CancellationTokenSource(OpenSshLimits.Control, _clock);
            try
            {
                _ = await SshChild.Run(SshArguments.Exit(Socket), late.Token).ConfigureAwait(false);
                _ = await Ended.WaitAsync(late.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // It doesn't answer; the kill below ends it.
            }
        }

        SshChild.Kill(_process);
        _ = await Ended.ConfigureAwait(false);
        _process.Dispose();
        _folder.Delete(recursive: true);
    }

    private static string SocketIn(DirectoryInfo folder) => Path.Combine(folder.FullName, "s");

    private static string KeyIn(DirectoryInfo folder) => Path.Combine(folder.FullName, "k");

    private async Task<string> End()
    {
        await _process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        lock (_gate)
        {
            return LinkRules.Clean(_said.LastOrDefault() ?? "ssh ended");
        }
    }

    private void Hear(string? line)
    {
        if (line is null)
        {
            return;
        }

        if (SshTalk.ForbidsForward(line))
        {
            _ = Interlocked.Increment(ref _forbidden);
        }

        if (SshTalk.IsNoise(line) || string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        lock (_gate)
        {
            _said.Add(line);
            if (_said.Count > Kept)
            {
                _said.RemoveAt(0);
            }
        }
    }
}

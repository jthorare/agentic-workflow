using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace Aw.RemoteLink.Tests.Ssh;

/// <summary>
/// An ssh server of the test's own: the current user, a free loopback port, a throwaway host key, and one temp folder. Every command runs with HOME in that folder,
/// so no test can reach the real home, the real 'authorized_keys' or the computer's own Sindri. The computer's ssh service is never touched.
/// </summary>
internal sealed class ScratchSshd : IDisposable
{
    private static readonly string[] _programs = ["/usr/sbin/sshd", "/snap/core24/current/usr/sbin/sshd"];
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("aw-link-sshd-");
    private Process? _server;

    private ScratchSshd()
    {
        Port = FreePort();
        _ = Directory.CreateDirectory(Path.Combine(Home, ".ssh"));
        _ = Directory.CreateDirectory(Stubs);
    }

    internal int Port { get; }

    internal string Home => Path.Combine(_root.FullName, "home");

    internal string Stubs => Path.Combine(_root.FullName, "stubs");

    internal string AuthorizedKeys => Path.Combine(Home, ".ssh", "authorized_keys");

    internal string HostKey => Path.Combine(_root.FullName, "host_key");

    internal string Log => File.ReadAllText(Path.Combine(_root.FullName, "sshd.log"));

    /// <summary>Starts a server that lets <paramref name="key"/> in, or skips the test on a box with no sshd program.</summary>
    internal static async Task<ScratchSshd> Start(EnclaveKey key, params string[] options)
    {
        var program = OperatingSystem.IsLinux() ? _programs.FirstOrDefault(File.Exists) : null;
        Assert.SkipWhen(program is null, "needs Linux and an sshd program");
        var made = new ScratchSshd();
        await File.WriteAllTextAsync(made.AuthorizedKeys, key.Line("scratch"), TestContext.Current.CancellationToken);
        await made.Run(program, options);
        return made;
    }

    internal static int FreePort()
    {
        using var taken = new TcpListener(IPAddress.Loopback, 0);
        taken.Start();
        return ((IPEndPoint)taken.LocalEndpoint).Port;
    }

    /// <summary>Puts a program on the PATH of every command this server runs.</summary>
    internal async Task Stub(string name, string body)
    {
        var file = Path.Combine(Stubs, name);
        await File.WriteAllTextAsync(file, "#!/bin/sh\n" + body + "\n", TestContext.Current.CancellationToken);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /// <summary>Ends the process of every open connection. The server itself goes on and takes new ones.</summary>
    internal void Cut()
    {
        Freeze();
        Signal("KILL", Connections());
    }

    /// <summary>Stops the processes of every open connection without a word to the other side, as a computer that fell asleep.</summary>
    internal void Freeze()
    {
        // The server may be starting one more process for a connection that just signed in. A stopped process starts none, so this ends when the list stays the same.
        List<string> stopped = [];
        while (Connections() is var now && !now.SequenceEqual(stopped, StringComparer.Ordinal))
        {
            Signal("STOP", now);
            stopped = now;
        }
    }

    public void Dispose()
    {
        if (_server is { HasExited: false } server)
        {
            Cut();
            server.Kill();
            server.WaitForExit();
        }

        _server?.Dispose();
        _root.Delete(recursive: true);
    }

    private static string Keygen(string file)
    {
        using var made = Process.Start(new ProcessStartInfo("ssh-keygen", ["-q", "-t", "ed25519", "-N", string.Empty, "-f", file]))!;
        made.WaitForExit();
        Assert.Equal(0, made.ExitCode);
        return file;
    }

    private async Task Run(string program, string[] options)
    {
        string At(string name) => Path.Combine(_root.FullName, name);
        string[] config =
        [
            string.Create(CultureInfo.InvariantCulture, $"Port {Port}"),
            "ListenAddress 127.0.0.1",
            "HostKey " + Keygen(HostKey),
            "PidFile none",
            "AuthorizedKeysFile " + AuthorizedKeys,
            "UsePAM no",
            "StrictModes no",
            "PasswordAuthentication no",
            "KbdInteractiveAuthentication no",
            "LogLevel VERBOSE",
            $"ForceCommand /usr/bin/env -i SSH_CONNECTION=\"$SSH_CONNECTION\" HOME={Home} PATH={Stubs}:/usr/bin:/bin /bin/sh -c \"$SSH_ORIGINAL_COMMAND\"",
            .. options,
        ];
        await File.WriteAllLinesAsync(At("sshd_config"), config, TestContext.Current.CancellationToken);
        _server = Process.Start(new ProcessStartInfo(program, ["-D", "-f", At("sshd_config"), "-E", At("sshd.log")]))!;
        for (var tries = 0; !await Answers(); tries++)
        {
            Assert.True(tries < 100 && !_server.HasExited, "the scratch sshd didn't start: " + (File.Exists(At("sshd.log")) ? Log : "no log"));
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }

    private async Task<bool> Answers()
    {
        using var probe = new TcpClient(AddressFamily.InterNetwork);
        try
        {
            await probe.ConnectAsync(IPAddress.Loopback, Port, TestContext.Current.CancellationToken);
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    private static void Signal(string name, List<string> processes)
    {
        if (processes.Count > 0)
        {
            using var kill = Process.Start(new ProcessStartInfo("/bin/kill", ["-" + name, .. processes]) { RedirectStandardError = true, UseShellExecute = false })!;
            kill.WaitForExit();
        }
    }

    // Only processes below the server this object started. One connection has several of them, and each holds the socket. The parent comes from each process's own
    // 'stat': Linux may leave entries out of the 'children' list while one of them ends.
    private List<string> Connections()
    {
        var parents = Directory.GetDirectories("/proc").Select(Path.GetFileName).OfType<string>().Where(static n => n.All(char.IsAsciiDigit))
            .Select(static n => (Id: n, Parent: ParentOf(n))).ToList();
        List<string> below = [_server!.Id.ToString(CultureInfo.InvariantCulture)];
        for (var i = 0; i < below.Count; i++)
        {
            below.AddRange(parents.Where(p => string.Equals(p.Parent, below[i], StringComparison.Ordinal)).Select(static p => p.Id));
        }

        return below[1..];
    }

    // "<id> (<name>) <state> <parent> ...", and null for a process that ended. A dead one that nobody collected (state Z) holds no socket.
    private static string? ParentOf(string process)
    {
        try
        {
            var stat = File.ReadAllText($"/proc/{process}/stat");
            var rest = stat[(stat.LastIndexOf(')') + 2)..].Split(' ');
            return string.Equals(rest[0], "Z", StringComparison.Ordinal) ? null : rest[1];
        }
        catch (IOException)
        {
            return null;
        }
    }
}

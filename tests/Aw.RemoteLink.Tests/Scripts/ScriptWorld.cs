using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using Aw.Kernel.Testing;

namespace Aw.RemoteLink.Tests.Scripts;

/// <summary>
/// One temp folder per test, with a HOME inside it, a folder of stub programs that come first on PATH, and a way to run the REAL command strings the link sends
/// (taken from the C# constants through 'AuthorizedKeysCommands' and 'SindriCommands') under sh, dash, bash --posix, zsh or busybox sh, as the computer's login shell
/// does with '$SHELL -c "&lt;command&gt;"'. It never touches the real home. macOS itself is not run: the BSD behaviour is stubbed.
/// </summary>
internal sealed class ScriptWorld : IDisposable
{
    private static readonly string[] _binFolders = ["/usr/bin", "/bin", "/usr/sbin", "/sbin"];

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("aw-link-sh-");
    private readonly List<int> _started = [];
    private bool _isolated;

    internal ScriptWorld(string homeName = "home")
    {
        Home = Path.Combine(_root.FullName, homeName);
        Stubs = Path.Combine(_root.FullName, "stubs");
        _ = Directory.CreateDirectory(Home);
        _ = Directory.CreateDirectory(Stubs);
    }

    internal static TheoryData<string> Shells => ["sh", "dash", "bash", "zsh", "busybox"];

    /// <summary>Gets the shells that run the programs on PATH. busybox sh runs its own grep, mv and stat whatever PATH says, so a stub would prove nothing there.</summary>
    internal static TheoryData<string> StubShells => ["sh", "dash", "bash", "zsh"];

    internal static TheoryData<string, string> ShellsAndHomes => With(Shells);

    internal static TheoryData<string, string> StubShellsAndHomes => With(StubShells);

    private static TheoryData<string, string> With(TheoryData<string> shells)
    {
        var data = new TheoryData<string, string>();
        foreach (var shell in shells.Select(static row => row.Data))
        {
            foreach (var home in new[] { "home", "with space", "it's here" })
            {
                data.Add(shell, home);
            }
        }

        return data;
    }

    internal string Root => _root.FullName;

    internal string Home { get; }

    internal string Stubs { get; }

    internal string Ssh => Path.Combine(Home, ".ssh");

    internal string AuthorizedKeys => Path.Combine(Ssh, "authorized_keys");

    /// <summary>
    /// Returns a world for the shell. Skips on Windows, and when the shell is not installed on a developer's box; on CI
    /// (CI=true) a missing shell fails, so these tests can't go green by not running.
    /// </summary>
    internal static ScriptWorld For(string shell, string homeName = "home")
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the scripts run under a POSIX shell");
        if (Find(shell) is null)
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.Ordinal), $"{shell} is not installed; CI must install it");
            Assert.Skip($"{shell} is not installed");
        }

        return new ScriptWorld(homeName);
    }

    internal static string? Find(string tool) =>
        _binFolders.Select(dir => Path.Combine(dir, tool)).FirstOrDefault(File.Exists);

    /// <summary>Writes an executable stub that comes first on PATH.</summary>
    internal string Stub(string name, string body) => ExecutableScript.Write(Path.Combine(Stubs, name), body);

    /// <summary>Makes PATH hold the stub folder only, with a link to each named real tool, so a tool that is not named is absent.</summary>
    internal void Isolate(params string[] tools)
    {
        _isolated = true;
        foreach (var tool in tools)
        {
            if (Find(tool) is { } real && !File.Exists(Path.Combine(Stubs, tool)))
            {
                _ = File.CreateSymbolicLink(Path.Combine(Stubs, tool), real);
            }
        }
    }

    internal void Track(int pid) => _started.Add(pid);

    internal async Task<ScriptRun> Run(string shell, string command, IReadOnlyDictionary<string, string>? extra = null)
    {
        var info = new ProcessStartInfo(Find(shell)!) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true };
        if (shell == "bash")
        {
            info.ArgumentList.Add("--posix");
        }
        else if (shell == "busybox")
        {
            info.ArgumentList.Add("sh");
        }

        info.ArgumentList.Add("-c");
        info.ArgumentList.Add(command);
        info.Environment.Clear();
        info.Environment["HOME"] = Home;
        info.Environment["PATH"] = _isolated ? Stubs : Stubs + ":/usr/bin:/bin";
        foreach (var pair in extra ?? ImmutableDictionary<string, string>.Empty)
        {
            info.Environment[pair.Key] = pair.Value;
        }

        using var process = ExecutableScript.StartWhenNotBusy(info);
        process.StandardInput.Close();
        var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        var output = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        return new ScriptRun(process.ExitCode, output.TrimEnd('\n'), await error);
    }

    /// <summary>Waits until the file holds at least <paramref name="lines"/> lines; a stub started in the background writes it.</summary>
    internal static string[] WaitForLines(string path, int lines)
    {
        for (var waited = 0; waited < 10_000; waited += 20)
        {
            if (File.Exists(path) && File.ReadAllLines(path) is { } read && read.Length >= lines)
            {
                return read;
            }

            RealTime.Sleep(TimeSpan.FromMilliseconds(20));
        }

        throw new TimeoutException(string.Create(CultureInfo.InvariantCulture, $"{path} never got {lines} lines"));
    }

    internal static bool Alive(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        foreach (var pid in _started)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                process.Kill();
            }
            catch (ArgumentException)
            {
                // Already gone.
            }
            catch (InvalidOperationException)
            {
                // Already gone.
            }
        }

        if (!OperatingSystem.IsWindows())
        {
            OpenFolders();
        }

        _root.Delete(recursive: true);
    }

    // A test may take write access off a folder; the delete needs it back.
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private void OpenFolders()
    {
        foreach (var dir in Directory.EnumerateDirectories(_root.FullName, "*", SearchOption.AllDirectories).Prepend(_root.FullName))
        {
            File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }
}

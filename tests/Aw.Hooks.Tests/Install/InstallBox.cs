using Aw.Hooks.Host;
using Aw.Hooks.Host.Commands;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Hooks.Tests.Install;

/// <summary>A throwaway home with a runnable 'aw-hook' in it. Every run goes through the real command table and composition.</summary>
internal sealed class InstallBox : IDisposable
{
    private readonly Dictionary<string, string> _environment;

    internal InstallBox(bool binary = true)
    {
        Root = Path.Combine(Path.GetTempPath(), "aw-hook-install-" + Path.GetRandomFileName());
        _ = Directory.CreateDirectory(Root);
        Binary = Path.Combine(Root, "state", "bin", "cs", "current", "aw-hook");
        _environment = new(StringComparer.Ordinal) { ["HOME"] = Root, ["AW_STATE_DIR"] = Path.Combine(Root, "state"), ["AW_LOG_LEVEL"] = "none" };
        if (binary)
        {
            _ = Write(Binary, "");   // never run: the installer only looks at the mode
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(Binary, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            }
        }
    }

    internal string Root { get; }

    internal string Binary { get; }

    internal string Claude => Path.Combine(Root, ".claude", "settings.json");

    internal string Codex => Path.Combine(Root, ".codex", "hooks.json");

    internal string Cursor => Path.Combine(Root, ".cursor", "hooks.json");

    internal string Antigravity => Path.Combine(Root, ".gemini", "config", "hooks.json");

    internal string this[string name]
    {
        set => _environment[name] = value;
    }

    internal static string Write(string path, string text)
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return text;
    }

    internal Task<InstallRun> Install(params string[] args) => Run(["install", .. args], stdin: "");

    internal async Task<InstallRun> Run(string[] args, string stdin)
    {
        var services = Composition.Compose(new ServiceCollection(), name => _environment.GetValueOrDefault(name), new FakeTimeProvider(new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero)));
        await using var provider = services.BuildServiceProvider();
        using var input = new StringReader(stdin);
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exit = await CommandTable.RunAsync(args, provider, input, output, error);
        return new InstallRun(exit, output.ToString(), error.ToString());
    }

    public void Dispose() => Directory.Delete(Root, recursive: true);
}

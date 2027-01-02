namespace Aw.Sindri.Tests.Sessions;

/// <summary>Where the shared contract fixtures are: tests/fixtures/sessions (a /proc-shaped tree and Claude's records), tests/fixtures/fleet and tests/fixtures/launcher.</summary>
internal static class SessionFixtures
{
    /// <summary>The uid the fixture tree treats as its own (manifest.json 'ownUid').</summary>
    public const int OwnUid = 1000;

    private static readonly Lazy<string> _procCopy = new(CopyProc);

    public static string Root { get; } = FindRoot();

    /// <summary>A copy of the /proc-shaped tree with the symlinks of proc-links.tsv, which git doesn't hold: /review refuses a repo with a tracked link out of the tree.</summary>
    public static string Proc => _procCopy.Value;

    public static string Macos => Path.Combine(Root, "tests", "fixtures", "sessions", "macos");

    public static string ClaudeSessions => Path.Combine(Root, "tests", "fixtures", "sessions", "claude-sessions");

    public static string Fleet => Path.Combine(Root, "tests", "fixtures", "fleet");

    public static string Launcher => Path.Combine(Root, "tests", "fixtures", "launcher");

    public static byte[] Builtins() => File.ReadAllBytes(Path.Combine(Root, "config", "launcher", "builtins.json"));

    private static string CopyProc()
    {
        var sessions = Path.Combine(Root, "tests", "fixtures", "sessions");
        var source = Path.Combine(sessions, "proc");
        var copy = Directory.CreateTempSubdirectory("aw-sessions-proc").FullName;
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Directory.Delete(copy, recursive: true);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(copy, Path.GetRelativePath(source, file));
            _ = Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        foreach (var line in File.ReadLines(Path.Combine(sessions, "proc-links.tsv")))
        {
            var (link, target) = line.Split('\t') is [var left, var right] ? (Path.Combine(copy, left), right) : throw new InvalidDataException($"proc-links.tsv: '{line}' is not a path, a tab and a target.");
            _ = Directory.CreateDirectory(Path.GetDirectoryName(link)!);
            _ = File.CreateSymbolicLink(link, target);
        }

        return copy;
    }

    private static string FindRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AgenticWorkflow.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("No AgenticWorkflow.slnx above the test's base directory.");
    }
}

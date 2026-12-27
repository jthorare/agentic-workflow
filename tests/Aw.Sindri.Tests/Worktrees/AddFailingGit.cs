using System.Globalization;
using Aw.Kernel.Testing;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>A stand-in git for the 'worktree add' alone: its first adds print a message and exit 128, the later ones are the real git's.</summary>
/// <param name="folder">The folder that holds the stand-in, its message and its log.</param>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
internal sealed class AddFailingGit(string folder)
{
    private readonly string _folder = folder;
    private readonly string _log = Path.Combine(folder, "git.log");

    /// <summary>How many adds were run.</summary>
    internal async Task<int> Adds() => (await File.ReadAllLinesAsync(_log, TestContext.Current.CancellationToken)).Length;

    /// <summary>Writes the stand-in and answers its path. <paramref name="before"/> is a shell line that a failing add runs first: what git leaves behind before it fails.</summary>
    internal string Write(string message, int failures, string before = ":")
    {
        var said = Path.Combine(_folder, "message");
        File.WriteAllText(said, message + "\n");
        string[] lines =
        [
            $"printf '%s\\n' \"$*\" >> '{_log}'",
            $"[ \"$(wc -l < '{_log}')\" -gt {failures.ToString(CultureInfo.InvariantCulture)} ] && exec git \"$@\"",
            before,
            $"cat '{said}' >&2",
            "exit 128",
            string.Empty,
        ];
        return ExecutableScript.Write(Path.Combine(_folder, "git"), string.Join('\n', lines));
    }
}

using System.Globalization;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Infrastructure.Files;

/// <summary>
/// The command lines the macOS process scan takes from "ps -ww -o pid=,args=" (#6487). lsof names a process by its program only,
/// and the worktree sweep finds a running gate by the first words of the command line.
/// </summary>
internal static class PsCommandLines
{
    /// <summary>The program whose command line matters: aw-meta, installed or the dev apphost of the same name.</summary>
    internal const string Program = "aw-meta";

    /// <summary>The processes ps is asked about: those lsof named aw-meta, without the scanner and its ancestors, which never count as a running gate.</summary>
    /// <param name="found">What lsof listed, invokers marked.</param>
    /// <returns>Their process ids.</returns>
    internal static IReadOnlyList<int> Asked(IReadOnlyList<ProcessLocation> found) =>
        [.. found.Where(p => !p.IsInvoker && string.Equals(p.Command, Program, StringComparison.Ordinal)).Select(p => p.Pid)];

    /// <summary>Reads "pid args" lines. A line that does not start with a process id, or has nothing after it, is left out, so its process counts as not answered.</summary>
    /// <param name="output">The ps output.</param>
    /// <returns>The arguments ps printed for each process id.</returns>
    internal static IReadOnlyDictionary<int, string> Parse(string output)
    {
        var lines = new Dictionary<int, string>();
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var text = line.Trim();
            var space = text.IndexOf(' ', StringComparison.Ordinal);
            if (space > 0 && int.TryParse(text.AsSpan(0, space), NumberStyles.None, CultureInfo.InvariantCulture, out var pid))
            {
                lines[pid] = text[(space + 1)..].TrimStart();
            }
        }

        return lines;
    }

    /// <summary>
    /// The command line from the program's name on: "/opt/my tools/aw-meta gate-run 7" gives "aw-meta gate-run 7", so a space in the
    /// program's folder can't move the words. ps separates arguments by spaces and so does a folder's name; the first "aw-meta" that
    /// ends a path and a word is taken as the program.
    /// </summary>
    /// <param name="args">The arguments ps printed.</param>
    /// <returns>The command line, or null when it does not name aw-meta: the process is not the one lsof saw (its id went to another program), or ps could not read its arguments and printed "(aw-meta)".</returns>
    internal static string? FromProgram(string args)
    {
        for (var at = args.IndexOf(Program, StringComparison.Ordinal); at >= 0; at = args.IndexOf(Program, at + 1, StringComparison.Ordinal))
        {
            var end = at + Program.Length;
            if ((at == 0 || args[at - 1] == '/') && (end == args.Length || args[end] == ' '))
            {
                return args[at..];
            }
        }

        return null;
    }
}

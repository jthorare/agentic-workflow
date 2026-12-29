using System.Globalization;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// Reads which processes were started with one environment entry, from "ps -xEww -o pid=,command=". ps prints the environment right after the
/// arguments, so an entry counts only behind the command line that ps prints without -E.
/// </summary>
internal static class PsEnvironment
{
    internal static readonly string[] WithEnvironment = ["-xEww", "-o", "pid=,command="];
    internal static readonly string[] WithoutEnvironment = ["-xww", "-o", "pid=,command="];

    internal static IReadOnlySet<int> StartedWith(string name, string value, string withEnvironment, string withoutEnvironment)
    {
        ArgumentNullException.ThrowIfNull(withEnvironment);
        ArgumentNullException.ThrowIfNull(withoutEnvironment);
        var entry = " " + name + "=" + value + " ";
        var commands = Rows(withoutEnvironment).ToLookup(static row => row.Pid, static row => row.Text);
        return Rows(withEnvironment)
            .Where(row => commands[row.Pid].Any(command => row.Text.StartsWith(command, StringComparison.Ordinal)
                && (row.Text[command.Length..] + " ").Contains(entry, StringComparison.Ordinal)))
            .Select(static row => row.Pid)
            .ToHashSet();
    }

    private static IEnumerable<(int Pid, string Text)> Rows(string output)
    {
        foreach (var line in output.Split('\n'))
        {
            var row = line.Trim();
            var space = row.IndexOf(' ', StringComparison.Ordinal);
            if (space > 0 && int.TryParse(row.AsSpan(0, space), NumberStyles.None, CultureInfo.InvariantCulture, out var pid))
            {
                yield return (pid, row[(space + 1)..]);
            }
        }
    }
}

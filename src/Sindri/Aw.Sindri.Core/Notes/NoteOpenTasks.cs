using System.Text.RegularExpressions;

namespace Aw.Sindri.Core.Notes;

/// <summary>The "Open tasks from earlier days" block at the top of today's page (notes page spec §4.2).</summary>
public static partial class NoteOpenTasks
{
    /// <summary>Collects the tasks still open across earlier daily notes.</summary>
    /// <param name="earlier">The text of each earlier daily note, by day.</param>
    /// <returns>Newest day first, lines in file order; a task done on a later day or listed again on a later day shows once.</returns>
    public static IReadOnlyList<NoteOpenTask> Carry(IReadOnlyDictionary<DateOnly, string> earlier)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);   // a newer day's line, open or done, settles the older ones
        var tasks = new List<NoteOpenTask>();
        foreach (var (day, text) in earlier.OrderByDescending(e => e.Key))
        {
            var open = new List<string>();
            foreach (var line in text.Split('\n'))
            {
                if (Checkbox.Match(line) is { Success: true } m && seen.Add(m.Groups["t"].Value) && m.Groups["b"].Value == " ")
                {
                    open.Add(m.Groups["t"].Value);
                }
            }

            tasks.AddRange(open.Select(t => new NoteOpenTask(day, t)));
        }

        return tasks;
    }

    [GeneratedRegex(@"^\s*[-*]\s+\[(?<b> |x|X)\]\s+(?<t>.+?)\s*$", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Checkbox { get; }
}

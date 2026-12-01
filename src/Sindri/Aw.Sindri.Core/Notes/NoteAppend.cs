using System.Globalization;

namespace Aw.Sindri.Core.Notes;

/// <summary>The pure half of a capture: adds one line under the "Captured" heading of a daily note.</summary>
public static class NoteAppend
{
    private const string Heading = "## Captured";
    private const string TaskMark = "[ ]";

    /// <summary>Adds <paramref name="line"/> under "## Captured" in <paramref name="fileText"/>.</summary>
    /// <param name="fileText">The current text of today's note; empty when the file does not exist yet.</param>
    /// <param name="date">The day of the note, from the caller's clock.</param>
    /// <param name="time">The time stamp of the line, from the caller's clock.</param>
    /// <param name="line">What the person typed; a leading "[ ]" makes it a task.</param>
    /// <returns>The new text and the added line, or null when the line is empty or spans several lines.</returns>
    public static NoteAppendResult? Apply(string fileText, DateOnly date, TimeOnly time, string line)
    {
        ArgumentNullException.ThrowIfNull(fileText);
        ArgumentNullException.ThrowIfNull(line);
        var typed = line.Trim();
        if (typed.Contains('\n', StringComparison.Ordinal) || typed.Contains('\r', StringComparison.Ordinal))
        {
            return null;
        }

        var isTask = typed.StartsWith(TaskMark, StringComparison.Ordinal);
        var body = isTask ? typed[TaskMark.Length..].Trim() : typed;
        if (body.Length == 0)
        {
            return null;
        }

        var stamp = time.ToString("HH:mm", CultureInfo.InvariantCulture);
        var entry = isTask ? $"- [ ] {stamp} {body}" : $"- {stamp} {body}";
        return new NoteAppendResult(Insert(fileText, date, entry), entry);
    }

    private static string Insert(string text, DateOnly date, string entry)
    {
        if (text.Length == 0)
        {
            var title = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return $"# {title}\n\n{Heading}\n\n{entry}\n";
        }

        var lines = new List<string>(text.Split('\n'));
        var heading = lines.FindIndex(l => l.TrimEnd() == Heading);
        if (heading < 0)
        {
            var lead = text.EndsWith('\n') ? "\n" : "\n\n";
            return $"{text}{lead}{Heading}\n\n{entry}\n";
        }

        InsertUnder(lines, heading, entry);
        return string.Join('\n', lines);
    }

    private static void InsertUnder(List<string> lines, int heading, string entry)
    {
        var end = lines.Count;
        for (var i = heading + 1; i < lines.Count; i++)
        {
            if (lines[i].StartsWith("## ", StringComparison.Ordinal))
            {
                end = i;
                break;
            }
        }

        var last = heading;
        for (var i = heading + 1; i < end; i++)
        {
            if (lines[i].Trim().Length > 0)
            {
                last = i;
            }
        }

        if (last == heading)
        {
            lines.InsertRange(heading + 1, ["", entry]);
        }
        else
        {
            lines.Insert(last + 1, entry);
        }
    }
}

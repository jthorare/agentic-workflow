namespace Aw.Sindri.Core.Notes;

/// <summary>Finds the code in a note's text: fenced blocks and inline code, where a link or a mention is plain text (#3036).</summary>
internal static class NoteCode
{
    /// <summary>The spans of the text that are code.</summary>
    /// <param name="text">The note's text.</param>
    /// <returns>Each fenced block, fence lines included, and each inline code span, backticks included.</returns>
    internal static IReadOnlyList<(int Start, int End)> Spans(string text)
    {
        var spans = new List<(int, int)>();
        var fenceStart = -1;
        var at = 0;
        while (at < text.Length)
        {
            var lineEnd = LineEnd(text, at);
            fenceStart = Line(text, at, lineEnd, fenceStart, spans);
            at = lineEnd;
        }

        if (fenceStart >= 0)
        {
            spans.Add((fenceStart, text.Length));   // a fence never closed runs to the end
        }

        return spans;
    }

    private static int LineEnd(string text, int at)
    {
        var end = text.IndexOf('\n', at);
        return end < 0 ? text.Length : end + 1;
    }

    // One line: a fence line opens or closes a block; any other line outside a block may hold inline code. Returns the open block's start, or -1.
    private static int Line(string text, int at, int lineEnd, int fenceStart, List<(int, int)> spans)
    {
        if (text.AsSpan(at, lineEnd - at).TrimStart().StartsWith("```", StringComparison.Ordinal))
        {
            return fenceStart < 0 ? at : Close(spans, fenceStart, lineEnd);
        }

        if (fenceStart < 0)
        {
            InlineSpans(text, at, lineEnd, spans);
        }

        return fenceStart;
    }

    /// <summary>Whether the span from <paramref name="start"/> for <paramref name="length"/> touches any code.</summary>
    /// <param name="spans">The code spans.</param>
    /// <param name="start">The span's first index.</param>
    /// <param name="length">The span's length.</param>
    /// <returns>True when the two overlap.</returns>
    internal static bool Touches(IEnumerable<(int Start, int End)> spans, int start, int length) => spans.Any(s => start < s.End && s.Start < start + length);

    private static int Close(List<(int, int)> spans, int fenceStart, int lineEnd)
    {
        spans.Add((fenceStart, lineEnd));
        return -1;
    }

    // `code` and ``code with ` inside``: a run of backticks closes at the next run of the same length on the line.
    private static void InlineSpans(string text, int from, int to, List<(int, int)> spans)
    {
        var i = from;
        while (i < to)
        {
            if (text[i] != '`')
            {
                i++;
                continue;
            }

            var run = RunLength(text, i, to);
            var close = FindRun(text, i + run, to, run);
            if (close < 0)
            {
                i += run;
                continue;
            }

            spans.Add((i, close + run));
            i = close + run;
        }
    }

    private static int RunLength(string text, int at, int to)
    {
        var n = 0;
        while (at + n < to && text[at + n] == '`')
        {
            n++;
        }

        return n;
    }

    private static int FindRun(string text, int from, int to, int length)
    {
        var i = from;
        while (i < to)
        {
            if (text[i] != '`')
            {
                i++;
                continue;
            }

            var run = RunLength(text, i, to);
            if (run == length)
            {
                return i;
            }

            i += run;
        }

        return -1;
    }
}

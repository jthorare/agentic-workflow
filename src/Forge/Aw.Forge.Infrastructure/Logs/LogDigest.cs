using System.Text;
using System.Text.RegularExpressions;
using Aw.Forge.Core.Pulls;

namespace Aw.Forge.Infrastructure.Logs;

/// <summary>
/// Picks the lines that explain a failure while a log goes by, in bounded memory: the first failures with the lines around
/// them, and the end of the log as of its last "##[error]" (a job goes on to clean up after it). A log that names no failure
/// that way gives its end and the first lines with a failure word.
/// </summary>
internal sealed partial class LogDigest
{
    private const int MaxLines = 40;
    private const int MaxCharacters = 4000;
    private const int MaxLineCharacters = 300;
    private const int TailLines = 15;
    private const int TailReserve = 8;
    private const int ReservedCharacters = 1500;
    private const int MaxMarkers = 1000;
    private const string Gap = "...";

    private readonly Blocks _named = new(before: 1, after: 8);
    private readonly Blocks _worded = new(before: 2, after: 4);
    private readonly Queue<(int At, string Line)> _tail = new();
    private readonly Dictionary<string, int> _markers = new(StringComparer.Ordinal);
    private (int At, string Line)[]? _tailAtError;
    private int _count;
    private bool _shortened;

    /// <summary>Takes the next line of the log: already redacted.</summary>
    /// <param name="line">The line.</param>
    internal void Add(string line)
    {
        var at = _count++;
        var kept = Short(line);
        var named = Named.IsMatch(line);
        if (named && _markers.Count < MaxMarkers)
        {
            _ = _markers.TryAdd(kept, at);
        }

        _named.Add(at, kept, named, _tail);
        _worded.Add(at, kept, Worded.IsMatch(line), _tail);
        _tail.Enqueue((at, kept));
        if (_tail.Count > TailLines)
        {
            _ = _tail.Dequeue();
        }

        if (line.Contains("##[error]", StringComparison.Ordinal))
        {
            _tailAtError = [.. _tail];
        }
    }

    /// <summary>The lines picked from what was added.</summary>
    /// <returns>The excerpt.</returns>
    internal CheckExcerpt Finish()
    {
        var tail = _tailAtError ?? [.. _tail];
        var end = tail.Length == 0 ? -1 : tail[^1].At;
        var picked = Pick(tail, end);
        var text = Join(picked);
        var more = _markers.Count(m => m.Value <= end && !picked.Values.Contains(m.Key, StringComparer.Ordinal));
        return new CheckExcerpt(text, more, _shortened || picked.Count < _count);
    }

    private SortedDictionary<int, string> Pick((int At, string Line)[] tail, int end)
    {
        var picked = new SortedDictionary<int, string>();
        var named = _named.Lines.Where(l => l.Key <= end).Select(static l => (At: l.Key, Line: l.Value)).ToList();
        Take(picked, named, MaxLines - TailReserve, MaxCharacters - ReservedCharacters);
        Take(picked, tail.Reverse().Take(TailReserve), MaxLines, MaxCharacters);
        if (named.Count == 0)
        {
            Take(picked, _worded.Lines.Where(l => l.Key <= end).Select(static l => (At: l.Key, Line: l.Value)), MaxLines, MaxCharacters);
        }

        Take(picked, tail.Reverse(), MaxLines, MaxCharacters);
        return picked;
    }

    private static void Take(SortedDictionary<int, string> picked, IEnumerable<(int At, string Line)> from, int lines, int characters)
    {
        var length = picked.Values.Sum(static l => l.Length + 1);
        foreach (var (at, line) in from)
        {
            if (picked.ContainsKey(at))
            {
                continue;
            }

            if (picked.Count >= lines || length + line.Length + 1 > characters)
            {
                return;
            }

            picked[at] = line;
            length += line.Length + 1;
        }
    }

    private static string Join(SortedDictionary<int, string> picked)
    {
        var text = new StringBuilder();
        var next = 0;
        foreach (var (at, line) in picked)
        {
            if (at != next)
            {
                _ = text.Append(Gap).Append('\n');
            }

            _ = text.Append(line).Append('\n');
            next = at + 1;
        }

        return text.ToString().TrimEnd('\n');
    }

    private string Short(string line)
    {
        if (line.Length <= MaxLineCharacters)
        {
            return line;
        }

        _shortened = true;
        return string.Concat(line.AsSpan(0, 200), " [cut] ", line.AsSpan(line.Length - 90));
    }

    // why: a line that names one failure for sure: a failed test (.NET, bash suites, Go, pytest), a compiler error, a failed assert
    [GeneratedRegex(@"^\s*(failed \S+\.\S+|not ok\b|FAIL(ED)?[:\s]|--- FAIL)|\berror [A-Z]{2,}\d+:|\bAssert\.\w+\(\) Failure", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Named { get; }

    [GeneratedRegex(@"##\[error\]|\berror\b|\bfail(ed|s|ure)?\b|\bexception\b|\bassert|\bexpected\b|^Traceback|\bpanic\b|\btimed out\b", RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Worded { get; }

    /// <summary>The first lines around matches, at most <see cref="MaxLines"/>.</summary>
    private sealed class Blocks(int before, int after)
    {
        private int _until = -1;

        internal SortedDictionary<int, string> Lines { get; } = [];

        internal void Add(int at, string line, bool match, Queue<(int At, string Line)> earlier)
        {
            if (match && Lines.Count < MaxLines)
            {
                foreach (var (from, text) in earlier.TakeLast(before))
                {
                    _ = Lines.TryAdd(from, text);
                }

                _until = at + after;
            }

            if (at <= _until && Lines.Count < MaxLines)
            {
                _ = Lines.TryAdd(at, line);
            }
        }
    }
}

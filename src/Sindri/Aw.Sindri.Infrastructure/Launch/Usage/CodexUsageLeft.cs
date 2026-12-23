using System.Text;
using Aw.Kernel.Providers;
using Aw.Sindri.Core.Usage;

namespace Aw.Sindri.Infrastructure.Launch.Usage;

/// <summary>
/// How much of Codex is left, as the newest figure in its rollouts says. Only the end of the most recently written files is read. The newest figure is the one Codex reported
/// last, whichever file holds it.
/// </summary>
/// <param name="root">The owner's sessions directory; a separate agent home can be another account and is not read.</param>
/// <param name="clock">The clock that says whether a window has started over.</param>
internal sealed class CodexUsageLeft(string root, TimeProvider clock) : IUsageLimitReader
{
    private const string Provider = "codex";
    private const string Marker = "\"rate_limits\"";
    private const int TailBytes = 64 * 1024;
    private const int MaxFiles = 32;

    public ProviderUsageLimit Read()
    {
        var now = clock.GetUtcNow();
        ProviderSignal? best = null;
        var damaged = false;
        foreach (var path in TranscriptFiles.Jsonl(root, since: null).OrderByDescending(File.GetLastWriteTimeUtc).Take(MaxFiles))
        {
            var found = Newest(path, now);
            damaged |= found.Damaged;
            if (found.Signal is { } signal && (best is null || signal.ObservedAt > best.ObservedAt))
            {
                best = signal;
            }
        }

        if (best is null)
        {
            return new(Provider, damaged ? UsageLimitState.Unreadable : UsageLimitState.Missing, ObservedAt: null, []);
        }

        // why: the parser counts a window that has started over as unused; nothing has read it since, so no share is answered
        return new(Provider, UsageLimitState.Ok, best.ObservedAt, [.. best.Windows.Select(w => new UsageWindow(w.Name, w.ResetsAt <= now ? null : w.UsedPct, w.ResetsAt))]);
    }

    // The last line with a figure that can be read; a damaged line after it is skipped.
    private static (ProviderSignal? Signal, bool Damaged) Newest(string path, DateTimeOffset now)
    {
        var lines = Tail(path);
        var damaged = false;
        for (var i = lines.Count - 1; i >= 0; i--)
        {
            if (!lines[i].Contains(Marker, StringComparison.Ordinal) || CodexRateLimits.Read([lines[i]], now) is not { } signal)
            {
                continue;
            }

            if (signal.Windows.Count > 0)
            {
                return (signal, damaged);
            }

            damaged = true;
        }

        return (null, damaged);
    }

    private static List<string> Tail(string path)
    {
        var lines = new List<string>();
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            _ = stream.Seek(-Math.Min(stream.Length, TailBytes), SeekOrigin.End);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            while (reader.ReadLine() is { } line)
            {
                lines.Add(line);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }

        return lines;
    }
}

using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// Transcript files, only stat'ed (collector spec §5.2, §5.3): the modification time of a path the state file or an open file link gave, else of the files the
/// catalog's 'transcripts' glob finds for the session id. A transcript's content is never opened.
/// </summary>
/// <param name="home">What '~' means in a catalog glob.</param>
/// <param name="sessionsUse">The home a launch of this process writes under instead of the owner's, as a prefix and a folder (CLAUDE_CONFIG_DIR), or null.</param>
/// <param name="agentHomes">'~/.claude' or '~/.codex' to the separate agent home that stands in for it: a launch that used its own login wrote there, so a glob under that prefix is tried under the home too.</param>
internal sealed class TranscriptFiles(string home, IReadOnlyCollection<KeyValuePair<string, string>> agentHomes, KeyValuePair<string, string>? sessionsUse = null) : ITranscripts
{
    private const int MaxMatches = 32;

    public TranscriptFiles(string home) : this(home, [])
    {
    }


    public DateTimeOffset? LastWrite(AgentEntry agent, SessionId? session, string? hinted)
    {
        ArgumentNullException.ThrowIfNull(agent);
        if (hinted is not null && Stat(hinted) is { } direct)
        {
            return direct;
        }

        if (agent.Transcripts is not { } glob || session is not { } id)
        {
            return null;
        }

        return Patterns(glob, id).SelectMany(static p => Expand(p).Take(MaxMatches)).Select(Stat).OfType<DateTimeOffset>().OrderDescending().Cast<DateTimeOffset?>().FirstOrDefault();
    }

    public bool Missing(AgentEntry agent, SessionId session)
    {
        ArgumentNullException.ThrowIfNull(agent);
        if (agent.Transcripts is not { } glob)
        {
            return false;
        }

        var patterns = Patterns(glob, session);
        try
        {
            // why: every folder, unlike LastWrite: one past a cap would read as a conversation that was never written. The first pattern is where the
            // sessions of this process write; without that folder nothing is known
            return Directory.Exists(Root(patterns[0])) && !patterns.Exists(static p => Every(p).Any(File.Exists));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // the glob for this session: where this process's sessions write, then the owner's home, then each home that stands in for it
    private List<string> Patterns(string glob, SessionId session)
    {
        var pattern = glob.Replace("{sessionId}", session.Value, StringComparison.Ordinal);
        List<string> patterns = [pattern.StartsWith('~') ? home + pattern[1..] : pattern];
        if (sessionsUse is { } used && pattern.StartsWith(used.Key, StringComparison.Ordinal))
        {
            patterns.Insert(0, used.Value + pattern[used.Key.Length..]);
        }

        patterns.AddRange(agentHomes.Where(h => pattern.StartsWith(h.Key, StringComparison.Ordinal)).Select(h => h.Value + pattern[h.Key.Length..]));
        return patterns;
    }

    // the folder before the first wildcard: without it nothing was ever written there
    private static string Root(string pattern)
    {
        var wild = pattern.AsSpan().IndexOfAny('*', '?');
        return Path.GetDirectoryName(wild < 0 ? pattern : pattern[..wild]) ?? "/";
    }

    internal static IEnumerable<string> Expand(string pattern)
    {
        IEnumerable<string> level = ["/"];
        foreach (var segment in pattern.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            level = segment.Contains('*', StringComparison.Ordinal) || segment.Contains('?', StringComparison.Ordinal)
                ? level.SelectMany(dir => Children(dir, segment))
                : level.Select(dir => Path.Combine(dir, segment));
        }

        return level;
    }

    // every match; from the first wildcard on, folders are read, so one that can't be read throws rather than looking empty
    private static IEnumerable<string> Every(string pattern)
    {
        IEnumerable<string> level = ["/"];
        var read = false;
        foreach (var segment in pattern.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            read |= segment.Contains('*', StringComparison.Ordinal) || segment.Contains('?', StringComparison.Ordinal);
            level = read
                ? level.Where(Directory.Exists).SelectMany(dir => Directory.EnumerateFileSystemEntries(dir, segment))
                : level.Select(dir => Path.Combine(dir, segment));
        }

        return level;
    }

    private static IEnumerable<string> Children(string directory, string pattern)
    {
        try
        {
            return [.. Directory.EnumerateFileSystemEntries(directory, pattern).Take(MaxMatches)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static DateTimeOffset? Stat(string path)
    {
        try
        {
            return File.Exists(path) ? new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

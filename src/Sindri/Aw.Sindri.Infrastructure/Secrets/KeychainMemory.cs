using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Secrets;

/// <summary>
/// The keychain's last answers, in memory only (#5742: an idle serve started `security` about 50 times a minute to read the same two entries). A found secret is kept for <see cref="FoundFor"/>, macOS's "not there" for
/// <see cref="MissingFor"/>; a timeout, a locked keychain or a missing tool is never kept, so the next read tries again. Nothing here logs or prints a value.
/// </summary>
/// <param name="clock">The clock.</param>
internal sealed class KeychainMemory(TimeProvider clock)
{
    /// <summary>How long a found secret is kept: a change made outside this process (another `sindri` command, Keychain Access) is seen after at most this long.</summary>
    internal static readonly TimeSpan FoundFor = TimeSpan.FromSeconds(60);

    /// <summary>How long "not there" is kept: short, because `sindri index connect` stores a new key from a process of its own.</summary>
    internal static readonly TimeSpan MissingFor = TimeSpan.FromSeconds(10);

    private readonly Lock _lock = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private long _generation;

    /// <summary>Answers from memory, or runs <paramref name="read"/> and keeps its answer when it may be kept.</summary>
    /// <param name="entry">The entry's `service/account`.</param>
    /// <param name="missingExit">The exit code that means only "no such entry", or null when the tool has none.</param>
    /// <param name="read">Asks the keychain.</param>
    /// <returns>The tool's run.</returns>
    internal ToolRun Get(string entry, int? missingExit, Func<ToolRun> read)
    {
        long generation;
        lock (_lock)
        {
            if (_entries.TryGetValue(entry, out var cached))
            {
                var elapsed = clock.GetElapsedTime(cached.StoredAt);
                if (elapsed >= TimeSpan.Zero && elapsed < cached.Ttl)
                {
                    return cached.Run;
                }

                _ = _entries.Remove(entry);
            }

            generation = _generation;
        }

        var started = clock.GetTimestamp();
        var run = read();
        if (RetentionFor(run, missingExit) is not { } ttl)
        {
            return run;
        }

        lock (_lock)
        {
            if (_generation == generation)
            {
                _entries[entry] = new Entry(run, started, ttl);
            }
        }

        return run;
    }

    /// <summary>Drops every kept answer, and any answer still being read.</summary>
    internal void Forget()
    {
        lock (_lock)
        {
            _generation++;
            _entries.Clear();
        }
    }

    private static TimeSpan? RetentionFor(ToolRun run, int? missingExit) => run switch
    {
        { Outcome: ToolOutcome.Exited, ExitCode: 0 } => FoundFor,
        { Outcome: ToolOutcome.Exited } when missingExit is { } missing && run.ExitCode == missing => MissingFor,
        _ => null,
    };

    private readonly record struct Entry(ToolRun Run, long StoredAt, TimeSpan Ttl);
}

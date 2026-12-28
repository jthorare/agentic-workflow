namespace Aw.Sindri.Features.RunDoctor;

/// <summary>The doctor checks that run at this moment, so that a person who waits can read which ones they are (issue 6585). Safe from any thread.</summary>
/// <param name="clock">Times the checks.</param>
internal sealed class RunningChecks(TimeProvider clock)
{
    private readonly Lock _gate = new();
    private readonly List<Entry> _open = [];

    /// <summary>Says that a check starts.</summary>
    /// <param name="name">The check, as a person reads it.</param>
    /// <returns>Dispose it when the check ends.</returns>
    internal IDisposable Begin(string name)
    {
        var entry = new Entry(this, name, clock.GetTimestamp());
        lock (_gate)
        {
            _open.Add(entry);
        }

        return entry;
    }

    /// <summary>The checks that run now, the one that started first in front.</summary>
    /// <returns>The checks.</returns>
    internal IReadOnlyList<RunningCheck> Now()
    {
        lock (_gate)
        {
            return [.. _open.Select(entry => new RunningCheck(entry.Name, clock.GetElapsedTime(entry.Since)))];
        }
    }

    private void End(Entry entry)
    {
        lock (_gate)
        {
            _ = _open.Remove(entry);
        }
    }

    private sealed class Entry(RunningChecks owner, string name, long since) : IDisposable
    {
        public string Name { get; } = name;

        public long Since { get; } = since;

        public void Dispose() => owner.End(this);
    }
}

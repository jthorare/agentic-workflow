namespace Aw.Sindri.Ui.Phone.Storage;

/// <summary>
/// Writes of typed text that wait up to half a second, so a keystroke doesn't wait for the disk. The timer's thread makes them, off the UI thread, and one write
/// runs at a time, so an older text never lands on a newer one. Whoever must know that the text is kept calls <see cref="Flush"/> or <see cref="Now"/>.
/// </summary>
#pragma warning disable CA1001 // why: Flush disposes the timer, and the timer ends in Flush
internal sealed class LateWrites(TimeProvider clock)
#pragma warning restore CA1001
{
    private static readonly TimeSpan _wait = TimeSpan.FromMilliseconds(500);

    // why: two locks, so that a key pressed while the disk is slow only notes its write and goes on
    private readonly Lock _noting = new();
    private readonly Lock _writing = new();
    private readonly Dictionary<string, Action> _waiting = new(StringComparer.Ordinal);
    private ITimer? _timer;

    /// <summary>Makes a write within half a second. A later one of the same place takes its turn.</summary>
    /// <param name="place">What is written.</param>
    /// <param name="write">Writes it; it runs on any thread.</param>
    internal void Later(string place, Action write)
    {
        lock (_noting)
        {
            _waiting[place] = write;
            // why: a timer that runs is left alone, or somebody who types on would never be written
            _timer ??= clock.CreateTimer(_ => Flush(), state: null, _wait, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>Writes before it returns, and drops what still waited for the same place.</summary>
    /// <param name="place">What is written.</param>
    /// <param name="write">Writes it.</param>
    internal void Now(string place, Action write)
    {
        lock (_writing)
        {
            lock (_noting)
            {
                _ = _waiting.Remove(place);
            }

            write();
        }
    }

    /// <summary>Makes everything that waits, before it returns. A write that runs on the timer's thread is waited for.</summary>
    internal void Flush()
    {
        lock (_writing)
        {
            Action[] writes;
            lock (_noting)
            {
                writes = [.. _waiting.Values];
                _waiting.Clear();
                _timer?.Dispose();
                _timer = null;
            }

            foreach (var write in writes)
            {
                write();
            }
        }
    }
}

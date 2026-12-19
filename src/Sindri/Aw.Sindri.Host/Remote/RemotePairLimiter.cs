namespace Aw.Sindri.Host.Remote;

/// <summary>
/// The cap on pairing attempts (boards PR 13): 10 a minute for the whole remote port, counted before a body is read. Behind an ssh tunnel every caller is
/// 127.0.0.1, so the cap is global, not per address. Only wrong codes spend it, so it slows guessing and never locks the owner out; a 128-bit code needs no cap to stay unguessable.
/// </summary>
/// <param name="clock">The clock the window runs on.</param>
internal sealed class RemotePairLimiter(TimeProvider clock)
{
    internal const int PerMinute = 10;

    private static readonly TimeSpan _window = TimeSpan.FromMinutes(1);

    private readonly Lock _gate = new();
    private DateTimeOffset _started;
    private int _count;

    /// <summary>Counts one attempt.</summary>
    /// <returns>Null when the attempt may go on, else how long until the next one may.</returns>
    internal TimeSpan? Take()
    {
        lock (_gate)
        {
            var now = clock.GetUtcNow();
            if (now - _started >= _window)
            {
                (_started, _count) = (now, 0);
            }

            if (_count >= PerMinute)
            {
                return _started + _window - now;
            }

            _count++;
            return null;
        }
    }
}

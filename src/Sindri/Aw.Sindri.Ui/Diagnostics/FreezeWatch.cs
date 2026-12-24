using System.Globalization;

namespace Aw.Sindri.Ui.Diagnostics;

/// <summary>Notices when the screen's thread stops answering (issue 5742): every half second a second thread asks it to run one empty step.</summary>
/// <param name="post">Queues a step on the screen's thread.</param>
/// <param name="shown">Whether the window is shown; a hidden one isn't asked.</param>
/// <param name="where">The page and the last command, read on the screen's thread. Names from the app's own lists, never anything typed.</param>
/// <param name="write">Writes one line; called off the screen's thread.</param>
/// <param name="clock">The clock the lengths are measured on.</param>
internal sealed class FreezeWatch(Action<Action> post, Func<bool> shown, Func<(string Page, string? Command)> where, Action<string> write, TimeProvider clock) : IDisposable
{
    /// <summary>How often the screen's thread is asked, and the longest answer that is not a freeze.</summary>
    internal static readonly TimeSpan Every = TimeSpan.FromMilliseconds(500);

    // A gap this long between two ticks means that this thread stood still too: a sleeping computer or a stopped process, no freeze.
    private static readonly TimeSpan _asleep = Every * 4;

    private readonly Lock _gate = new();
    private ITimer? _timer;
    private DateTimeOffset _ticked;
    private long _asked;
    private bool _waiting;
    private bool _slept;
    private string? _line;   // a freeze that was measured, to be written by the next tick

    /// <summary>Starts asking.</summary>
    public void Start() => _timer = clock.CreateTimer(static state => ((FreezeWatch)state!).Tick(), this, Every, Every);

    /// <summary>One half second: writes what the last answer measured, then asks again unless a question is still out.</summary>
    public void Tick()
    {
        string? line;
        var ask = false;
        lock (_gate)
        {
            var now = clock.GetUtcNow();
            _slept |= now - _ticked > _asleep;
            _ticked = now;
            (line, _line) = (_line, null);
            if (!_waiting && shown())
            {
                (_waiting, _slept, _asked, ask) = (true, false, clock.GetTimestamp(), true);
            }
        }

        if (line is not null)
        {
            write(line);
        }

        if (ask)
        {
            post(Answered);
        }
    }

    /// <inheritdoc />
    public void Dispose() => _timer?.Dispose();

    // Runs on the screen's thread: how long it took to get here is how long that thread did not answer.
    private void Answered()
    {
        var (page, command) = where();
        lock (_gate)
        {
            _waiting = false;
            var now = clock.GetUtcNow();
            var length = clock.GetElapsedTime(_asked);
            if (!_slept && now - _ticked <= _asleep && length > Every)
            {
                _line = string.Create(CultureInfo.InvariantCulture, $"{now.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}\t{(long)length.TotalMilliseconds}\t{page}\t{command ?? "-"}");
            }
        }
    }
}

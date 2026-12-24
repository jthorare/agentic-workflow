using System.Globalization;

namespace Aw.Sindri.Ui.Diagnostics;

/// <summary>
/// Notices when the screen's thread stops answering (issue 5742): while the window is shown, every half second a second thread asks it to run one
/// empty step. A step that takes more than half a second is a freeze. The line says how long there was no answer, from the last answer to the next.
/// </summary>
/// <param name="post">Queues a step on the screen's thread.</param>
/// <param name="where">The page and the last command, read on the screen's thread. Names from the app's own lists, never anything typed.</param>
/// <param name="write">Writes one line; called off the screen's thread, but for the last one when the app ends.</param>
/// <param name="clock">The clock the lengths are measured on.</param>
internal sealed class FreezeWatch(Action<Action> post, Func<(string Page, string? Command)> where, Action<string> write, TimeProvider clock) : IDisposable
{
    /// <summary>How often the screen's thread is asked, and the longest answer that is not a freeze.</summary>
    internal static readonly TimeSpan Every = TimeSpan.FromMilliseconds(500);

    /// <summary>The app's first seconds: it is still loading, so nothing is asked.</summary>
    internal static readonly TimeSpan Start = TimeSpan.FromSeconds(5);

    // A gap this long between two ticks means that this thread stood still too: a sleeping computer or a stopped process, no freeze.
    private static readonly TimeSpan _asleep = Every * 4;

    private readonly Lock _gate = new();
    private readonly DateTimeOffset _loaded = clock.GetUtcNow() + Start;
    private ITimer? _timer;        // there while the window is shown
    private DateTimeOffset _ticked;
    private long _asked;
    private long? _answered;       // when the screen's thread last answered; null after a pause, a sleep or at first
    private int _question;         // the question that is out: an answer to an older one is dropped
    private bool _waiting;
    private bool _slept;
    private string? _line;         // a freeze that was measured, to be written by the next tick

    /// <summary>The window is shown: asking starts, or goes on.</summary>
    public void Show()
    {
        lock (_gate)
        {
            if (_timer is not null)
            {
                return;
            }

            (_ticked, _answered, _waiting) = (clock.GetUtcNow(), null, false);
            _question++;
            _timer = clock.CreateTimer(static state => ((FreezeWatch)state!).Tick(), this, Every, Every);
        }
    }

    /// <summary>The window is hidden: nothing is asked and no timer runs.</summary>
    public void Hide()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
            _waiting = false;
            _question++;
        }
    }

    /// <summary>One half second: writes what the last answer measured, then asks again unless a question is still out.</summary>
    public void Tick()
    {
        string? line;
        int? ask = null;
        lock (_gate)
        {
            if (_timer is null)
            {
                return;
            }

            var now = clock.GetUtcNow();
            if (now - _ticked > _asleep)
            {
                (_slept, _answered) = (true, null);
            }

            _ticked = now;
            (line, _line) = (_line, null);
            if (!_waiting && now >= _loaded)
            {
                (_waiting, _slept, _asked) = (true, false, clock.GetTimestamp());
                ask = ++_question;
            }
        }

        if (line is not null)
        {
            write(line);
        }

        if (ask is { } question)
        {
            post(() => Answered(question));
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Hide();
        if (Interlocked.Exchange(ref _line, null) is { } line)
        {
            write(line);
        }
    }

    // Runs on the screen's thread: how long it took to get here is how long that thread did not answer.
    private void Answered(int question)
    {
        var (page, command) = where();
        lock (_gate)
        {
            if (question != _question)
            {
                return;   // asked before the window was hidden
            }

            var now = clock.GetUtcNow();
            var stoodStill = _slept || now - _ticked > _asleep;
            if (!stoodStill && clock.GetElapsedTime(_asked) > Every)
            {
                var silent = (long)clock.GetElapsedTime(_answered ?? _asked).TotalMilliseconds;
                _line = string.Create(CultureInfo.InvariantCulture, $"{now.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}\tno answer for {silent} ms\t{page}\t{command ?? "-"}");
            }

            _waiting = false;
            _answered = stoodStill ? null : clock.GetTimestamp();
        }
    }
}

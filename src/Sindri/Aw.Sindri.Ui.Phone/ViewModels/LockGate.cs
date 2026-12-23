namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// Decides when the app is locked: at a cold start, and after the chosen time in the background. It reads the wall clock, not a timer or a stopwatch:
/// iOS stops both while the phone sleeps. A clock that went back locks too.
/// </summary>
internal sealed class LockGate
{
    private DateTimeOffset? _left;

    /// <summary>Gets a value indicating whether the app is locked.</summary>
    internal bool IsLocked { get; private set; }

    /// <summary>Gets a value indicating whether the app is in the background, where the phone takes its picture of the screen.</summary>
    internal bool IsAway => _left is not null;

    /// <summary>Gets the number of the current question. An answer to an earlier one doesn't count.</summary>
    internal int Turn { get; private set; }

    /// <summary>Locks now.</summary>
    internal void Lock()
    {
        Turn++;
        IsLocked = true;
    }

    /// <summary>The app left the screen.</summary>
    /// <param name="now">The wall clock.</param>
    internal void Leave(DateTimeOffset now)
    {
        Turn++;
        _left ??= now;
    }

    /// <summary>The app is back on the screen.</summary>
    /// <param name="now">The wall clock.</param>
    /// <param name="on">Whether the lock is used.</param>
    /// <param name="after">How long the app may be away.</param>
    /// <returns>True when the app is locked now.</returns>
    internal bool Return(DateTimeOffset now, bool on, TimeSpan after)
    {
        if (_left is { } left)
        {
            var away = now - left;
            _left = null;
            if (on && (away < TimeSpan.Zero || away >= after))
            {
                Lock();
            }
        }

        return IsLocked;
    }

    /// <summary>The owner answered.</summary>
    /// <param name="passed">Whether the check passed.</param>
    /// <param name="turn">The <see cref="Turn"/> the question was asked in.</param>
    /// <returns>True when this unlocked the app.</returns>
    internal bool Answer(bool passed, int turn)
    {
        if (!passed || turn != Turn)
        {
            return false;
        }

        IsLocked = false;
        return true;
    }
}

namespace Aw.Sindri.Ui.Phone.LiveWall;

// The panes that left the screen and stay connected for a while: the last few, and none once the app or the link is away.
internal sealed partial class PhoneWallViewModel
{
    /// <summary>How long a terminal nobody sees stays open.</summary>
    internal static readonly TimeSpan WarmFor = TimeSpan.FromSeconds(30);

    /// <summary>The most terminals nobody sees that are open at once: a screenful of the open phone and one more.</summary>
    internal const int MostWarm = 3;

    private readonly List<WarmPane> _warm = [];   // the one left longest ago is first
    private bool _reachable = true;

    /// <inheritdoc />
    public void Reachable(bool on)
    {
        _reachable = on;
        if (!on)
        {
            Cool(static _ => true);
        }
    }

    public void Dispose()
    {
        Reachable(on: false);
        Keep(picture: false);
        Hide();
    }

    // Takes a pane off the screen. Its terminal waits in the pool, unless nobody could come back to it.
    private void Retire(int at)
    {
        var ((session, terminal), pane) = (_terminals[at], Panes[at]);
        _terminals.RemoveAt(at);
        Panes.RemoveAt(at);
        if (_kept)
        {
            return;   // a picture's terminal was closed already
        }

        if (!_reachable || terminal.IsOver || !Runs(session))
        {
            terminal.Dispose();
            return;
        }

        var warm = new WarmPane(session, terminal, pane);
        _warm.Add(warm);
        _ = Expire(session, warm.Taken);
        if (_warm.Count > MostWarm)
        {
            Cool(_warm[0]);
        }
    }

    // The session's pane as it was left, or null when it has to be opened anew.
    private WarmPane? Rewarm(string session)
    {
        if (_warm.Find(w => string.Equals(w.Session, session, StringComparison.Ordinal)) is not { } warm)
        {
            return null;
        }

        if (warm.Terminal.IsOver)
        {
            Cool(warm);   // why: a stream that ended meanwhile would show only its "Retry"
            return null;
        }

        _ = _warm.Remove(warm);
        warm.Dispose();
        return warm;
    }

    private async Task Expire(string session, CancellationToken taken)
    {
        try
        {
            await Task.Delay(WarmFor, _clock, taken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;   // it is on the screen again, or closed
        }

        Cool(w => string.Equals(w.Session, session, StringComparison.Ordinal));
    }

    private void Cool(Predicate<WarmPane> which)
    {
        foreach (var warm in _warm.FindAll(which))
        {
            Cool(warm);
        }
    }

    private void Cool(WarmPane warm)
    {
        if (_warm.Remove(warm))
        {
            warm.Dispose();
            warm.Terminal.Dispose();
        }
    }

    private bool Runs(string session) =>
        _sessions.Exists(s => string.Equals(s.Ref, session, StringComparison.Ordinal) && !string.Equals(s.State, Ended, StringComparison.Ordinal));
}

using System.Collections.ObjectModel;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.LiveWall;

/// <summary>
/// The phone's Live Wall tab: one pane closed, two side by side from <see cref="TwoPaneWidth"/> points on, a pill per live session, and a swipe to the
/// next. Only a shown pane has a terminal; leaving a pane or the tab closes it, so nothing streams that nobody sees. While the link is being made
/// again the panes keep their last picture over closed terminals.
/// </summary>
internal sealed partial class PhoneWallViewModel : ObservableObject, IPhoneTab, IDisposable
{
    internal const double TwoPaneWidth = 700;

    internal static readonly TimeSpan Every = TimeSpan.FromSeconds(5);

    internal const string NoSessions = "No sessions running. Agent sessions on your computer show here as soon as one starts.";

    /// <summary>What the wall says until the first read has ended.</summary>
    internal const string Loading = "Loading…";

    private const string Ended = "ended";

    private readonly Func<CancellationToken, Task<Result<SessionList>>> _list;
    private readonly Func<WallTarget, IWallTerminal> _open;
    private readonly List<(string Ref, IWallTerminal Terminal)> _terminals = [];
    private List<SessionRowView> _sessions = [];
    private string? _selected;
    private string? _first;   // the leftmost shown session: a row that leaves before it doesn't move the panes
    private readonly TimeProvider _clock;
    private readonly Action<string, WallTarget>? _chat;
    private CancellationTokenSource? _reading;
    private readonly ObservableCollection<WallPill> _pills = [];
    private int _columns = 1;
    private bool _shown;
    private bool _keep;   // the next Hide leaves the pictures
    private bool _kept;   // the panes are pictures: their terminals are closed

    /// <summary>The wall of the connected computer.</summary>
    /// <param name="context">What a tab of that computer gets.</param>
    /// <param name="chat">Puts the chat with a session over the tabs, under its name; null for a wall that offers none.</param>
    /// <returns>The wall.</returns>
    internal static PhoneWallViewModel For(PhoneTabContext context, Action<string, WallTarget>? chat = null) => new(
        token => context.Api.Sessions(context.Address(), new SessionQuery(), token), PhoneTerminal.For(context), context.Clock, chat);

    /// <summary>A wall over one computer's sessions.</summary>
    /// <param name="list">Reads the live sessions.</param>
    /// <param name="open">Opens a terminal of one session.</param>
    /// <param name="clock">Times the reads while the tab is up.</param>
    /// <param name="chat">Puts the chat with a session over the tabs, under its name; null for a wall that offers none.</param>
    internal PhoneWallViewModel(Func<CancellationToken, Task<Result<SessionList>>> list, Func<WallTarget, IWallTerminal> open, TimeProvider? clock = null, Action<string, WallTarget>? chat = null)
    {
        (_list, _open, _clock, _chat) = (list, open, clock ?? TimeProvider.System, chat);
        Reload = new PhoneCommand(() => Refresh(CancellationToken.None));
    }

    /// <inheritdoc />
    public PhoneCommand Reload { get; }

    /// <summary>Gets one pill per session.</summary>
    public IReadOnlyList<WallPill> Pills => _pills;

    /// <summary>Gets the terminals that show, left to right. A pane that stays keeps its control, so its scroll position stays too.</summary>
    public ObservableCollection<WallPane> Panes { get; } = [];

    /// <summary>Gets the line that says why there is no pane or no fresh list; empty otherwise.</summary>
    public string Message
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(OffersStart));
            OnChanged(nameof(OffersPlus));
        }
    } = Loading;

    /// <summary>Gets a value indicating whether the last read failed, so that a person can ask again.</summary>
    public bool CanRetry { get; private set => Set(ref field, value); }

    /// <inheritdoc />
    public void Shown(bool on)
    {
        if (on)
        {
            Show();
        }
        else
        {
            Hide();
        }
    }

    /// <inheritdoc />
    public void Keep(bool picture)
    {
        _keep = picture;
        if (!picture && _kept)
        {
            Close();
        }
    }

    /// <summary>The screen's width changed: the phone was opened, closed or turned.</summary>
    /// <param name="width">The tab's width in points.</param>
    internal void SetWidth(double width)
    {
        var columns = width >= TwoPaneWidth ? 2 : 1;
        if (columns == _columns)
        {
            return;   // only the height changed, as when the keyboard comes up: the panes stay
        }

        (_columns, _first) = (columns, null);
        Sync();
    }

    /// <summary>The tab came on screen.</summary>
    internal void Show()
    {
        Keep(picture: false);
        _shown = true;
        if (_reading is null)
        {
            _reading = new CancellationTokenSource();
            _ = Watch(_reading.Token);
        }

        Sync();
    }

    /// <summary>The tab left the screen or lost its link: the terminals close. The panes go too, unless they are to be kept as pictures.</summary>
    internal void Hide()
    {
        _shown = false;
        _reading?.Cancel();
        _reading?.Dispose();
        _reading = null;
        if (!_keep)
        {
            Close();
            return;
        }

        foreach (var (_, terminal) in _terminals)
        {
            terminal.Dispose();
        }

        _kept = true;
        Sync();
    }

    private void Close()
    {
        if (_kept)
        {
            _kept = false;
            _terminals.Clear();   // they were closed when the pictures were kept
            Panes.Clear();
        }

        // nobody sees an ended session's last screen any more, and Show must not open a terminal for it
        _ = _sessions.RemoveAll(static s => string.Equals(s.State, Ended, StringComparison.Ordinal));
        if (_sessions.Count == 0 && Message.Length == 0)
        {
            Message = Loading;   // no pane is left, and the next read has not answered
        }

        if (!_sessions.Exists(s => string.Equals(s.Ref, _selected, StringComparison.Ordinal)))
        {
            _selected = _sessions.Count > 0 ? _sessions[0].Ref : null;
        }

        Sync();
    }

    /// <summary>Reads the sessions again. A failed read keeps what shows; one that fails while the wall is off the screen says nothing.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>When the list is in.</returns>
    internal async Task Refresh(CancellationToken cancellationToken)
    {
        var read = await _list(cancellationToken).ConfigureAwait(true);
        if (read.IsError)
        {
            // why: a read that ran when the link went fails too, and its line would push the pictures down
            if (_shown)
            {
                var reading = SessionRefusals.IsNotReadYet(read.Error);
                (Message, CanRetry) = (reading ? Labels.ReadingAgentList : "Couldn't read the sessions: " + read.Error.Message, !reading);
            }

            _sessions = [.. _sessions.Select(static s => s with { Asking = null })];   // the question may be answered by now
            Sync();
            return;
        }

        FollowStarted(read.Value.Sessions);
        _sessions = KeepingEnded(read.Value.Sessions);
        (Message, CanRetry) = (_sessions.Count == 0 ? NoSessions : string.Empty, false);
        if (!_sessions.Exists(s => string.Equals(s.Ref, _selected, StringComparison.Ordinal)))
        {
            _selected = _sessions.Count > 0 ? _sessions[0].Ref : null;
        }

        Sync();
    }

    /// <summary>Shows one session's pane.</summary>
    /// <param name="session">The session's ref.</param>
    internal void Select(string session)
    {
        var at = IndexOf(session);
        if (at >= 0)
        {
            Pick(session, _sessions[FirstShown(at)].Ref);
        }
    }

    // why: ended rows left behind go before the panes are worked out, or a pane would open and close again as they leave
    private void Pick(string session, string first)
    {
        if (!string.Equals(first, _first, StringComparison.Ordinal))
        {
            _ = _sessions.RemoveAll(s => string.Equals(s.State, Ended, StringComparison.Ordinal) && !string.Equals(s.Ref, session, StringComparison.Ordinal));
        }

        (_selected, _first) = (session, first);
        Sync();
    }

    /// <summary>A swipe: the next screenful of panes, or the one before; it stops at the ends.</summary>
    /// <param name="by">+1 or -1.</param>
    internal void Step(int by)
    {
        var at = IndexOf(_selected);
        if (at < 0)
        {
            return;
        }

        // why: panes show a screenful at a time, so a step of one inside it would change nothing on the screen
        var from = FirstShown(at);
        var next = Math.Max(0, from + (by * _columns));
        if (next != from && next < _sessions.Count)
        {
            Pick(_sessions[next].Ref, _sessions[next].Ref);
        }
    }

    private int IndexOf(string? session) => _sessions.FindIndex(s => string.Equals(s.Ref, session, StringComparison.Ordinal));

    // the screenful stays where it is while the picked session is on it; otherwise it is the picked one's page
    private int FirstShown(int at)
    {
        var first = IndexOf(_first);
        return first >= 0 && at >= first && at < first + _columns && first + _columns <= _sessions.Count ? first : at - (at % _columns);
    }

    public void Dispose()
    {
        Keep(picture: false);
        Hide();
    }

    // why: a session starting or asking writes no ledger event, so the list is read on a clock while somebody looks
    private async Task Watch(CancellationToken stop)
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                await Task.Delay(Every, _clock, stop).ConfigureAwait(true);
                await Refresh(stop).ConfigureAwait(true);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // the tab left the screen
        }
    }

    // why: a session that ends on screen stays where it was, so another one's terminal doesn't slide under the owner's finger
    private List<SessionRowView> KeepingEnded(IReadOnlyList<SessionRowView> read)
    {
        var rows = read.ToList();
        for (var i = 0; i < _sessions.Count; i++)
        {
            var old = _sessions[i];
            if (_terminals.Exists(t => string.Equals(t.Ref, old.Ref, StringComparison.Ordinal)) && !rows.Exists(r => string.Equals(r.Ref, old.Ref, StringComparison.Ordinal)))
            {
                rows.Insert(Math.Min(i, rows.Count), old with { State = Ended });
            }
        }

        return rows;
    }
}

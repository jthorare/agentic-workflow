using System.Collections.ObjectModel;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.LiveWall;

/// <summary>
/// The phone's Live Wall tab: one pane closed, two side by side from <see cref="TwoPaneWidth"/> points on, a pill per live session, and a swipe to the
/// next. Only a shown pane has a terminal; leaving a pane or the tab closes it, so nothing streams that nobody sees.
/// </summary>
internal sealed class PhoneWallViewModel : ObservableObject, IPhoneTab, IDisposable
{
    internal const double TwoPaneWidth = 700;

    internal static readonly TimeSpan Every = TimeSpan.FromSeconds(5);

    internal const string NoSessions = "No sessions running. Agent sessions on your computer show here as soon as one starts.";

    private const string Ended = "ended";

    private readonly Func<CancellationToken, Task<Result<SessionList>>> _list;
    private readonly Func<WallTarget, IWallTerminal> _open;
    private readonly List<(string Ref, IWallTerminal Terminal)> _terminals = [];
    private List<SessionRowView> _sessions = [];
    private string? _selected;
    private string? _first;   // the leftmost shown session: a row that leaves before it doesn't move the panes
    private readonly TimeProvider _clock;
    private CancellationTokenSource? _reading;
    private string _pilled = string.Empty;
    private int _columns = 1;
    private bool _shown;

    /// <summary>The wall of the connected computer.</summary>
    /// <param name="context">What a tab of that computer gets.</param>
    /// <returns>The wall.</returns>
    internal static PhoneWallViewModel For(PhoneTabContext context) => new(
        token => context.Api.Sessions(context.Address(), new SessionQuery(), token), PhoneTerminal.For(context), context.Clock);

    /// <summary>A wall over one computer's sessions.</summary>
    /// <param name="list">Reads the live sessions.</param>
    /// <param name="open">Opens a terminal of one session.</param>
    /// <param name="clock">Times the reads while the tab is up.</param>
    internal PhoneWallViewModel(Func<CancellationToken, Task<Result<SessionList>>> list, Func<WallTarget, IWallTerminal> open, TimeProvider? clock = null)
    {
        (_list, _open, _clock) = (list, open, clock ?? TimeProvider.System);
        Reload = new PhoneCommand(() => Refresh(CancellationToken.None));
    }

    /// <inheritdoc />
    public PhoneCommand Reload { get; }

    /// <summary>Gets one pill per session.</summary>
    public IReadOnlyList<WallPill> Pills { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets the terminals that show, left to right. A pane that stays keeps its control, so its scroll position stays too.</summary>
    public ObservableCollection<WallPane> Panes { get; } = [];

    /// <summary>Gets the line that says why there is no pane or no fresh list; empty otherwise.</summary>
    public string Message { get; private set => Set(ref field, value); } = string.Empty;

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
        _shown = true;
        if (_reading is null)
        {
            _reading = new CancellationTokenSource();
            _ = Watch(_reading.Token);
        }

        Sync();
    }

    /// <summary>The tab left the screen: the terminals close.</summary>
    internal void Hide()
    {
        _shown = false;
        _reading?.Cancel();
        _reading?.Dispose();
        _reading = null;

        // nobody sees an ended session's last screen any more, and Show must not open a terminal for it
        _ = _sessions.RemoveAll(static s => string.Equals(s.State, Ended, StringComparison.Ordinal));
        if (!_sessions.Exists(s => string.Equals(s.Ref, _selected, StringComparison.Ordinal)))
        {
            _selected = _sessions.Count > 0 ? _sessions[0].Ref : null;
        }

        Sync();
    }

    /// <summary>Reads the sessions again. A failed read keeps what shows.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>When the list is in.</returns>
    internal async Task Refresh(CancellationToken cancellationToken)
    {
        var read = await _list(cancellationToken).ConfigureAwait(true);
        if (read.IsError)
        {
            Message = "Couldn't read the sessions: " + read.Error.Message;
            return;
        }

        _sessions = KeepingEnded(read.Value.Sessions);
        Message = _sessions.Count == 0 ? NoSessions : string.Empty;
        if (!_sessions.Any(s => string.Equals(s.Ref, _selected, StringComparison.Ordinal)))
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

    public void Dispose() => Hide();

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

    // why: new pill buttons every few seconds would throw away how far the row is scrolled
    private void Label(List<SessionRowView> wanted)
    {
        // lit: the panes on the screen, or the picked one while the tab is away
        bool Lit(SessionRowView s) => wanted.Count > 0
            ? wanted.Exists(w => string.Equals(w.Ref, s.Ref, StringComparison.Ordinal))
            : string.Equals(s.Ref, _selected, StringComparison.Ordinal);

        var pilled = string.Join('\n', _sessions.Select(s => string.Join('\t', s.Ref, s.Title, s.State, Lit(s) ? "on" : string.Empty)));
        if (string.Equals(pilled, _pilled, StringComparison.Ordinal))
        {
            return;
        }

        _pilled = pilled;
        Pills = [.. _sessions.Select(s => new WallPill(
            NameOf(s),
            ToneOf(s.State),
            Lit(s),
            new PhoneCommand(() => Select(s.Ref))))];
    }

    private void Sync()
    {
        var wanted = Wanted();
        Label(wanted);
        for (var i = _terminals.Count - 1; i >= 0; i--)
        {
            if (!wanted.Exists(s => string.Equals(s.Ref, _terminals[i].Ref, StringComparison.Ordinal)))
            {
                _terminals[i].Terminal.Dispose();
                _terminals.RemoveAt(i);
                Panes.RemoveAt(i);
            }
        }

        for (var i = 0; i < wanted.Count; i++)
        {
            var at = _terminals.FindIndex(t => string.Equals(t.Ref, wanted[i].Ref, StringComparison.Ordinal));
            if (at >= 0)
            {
                if (at != i)
                {
                    var moved = _terminals[at];
                    _terminals.RemoveAt(at);
                    _terminals.Insert(i, moved);
                    Panes.Move(at, i);
                }

                continue;
            }

            var terminal = _open(new WallTarget(wanted[i].Provider, wanted[i].Id));
            _terminals.Insert(i, (wanted[i].Ref, terminal));
            Panes.Insert(i, new WallPane(terminal.View));
        }

        for (var i = 0; i < wanted.Count; i++)
        {
            Panes[i].Say(NameOf(wanted[i]), WordOf(wanted[i].State), ToneOf(wanted[i].State));
        }
    }

    private static string WordOf(string state) => state.Length == 0 ? state : string.Concat(char.ToUpperInvariant(state[0]).ToString(), state.AsSpan(1));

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

    private static string NameOf(SessionRowView s) => s.Title is { Length: > 0 } title ? title : s.ProviderLabel;

    // why: picking the neighbor that already shows moves nothing
    private List<SessionRowView> Wanted()
    {
        var at = IndexOf(_selected);
        if (!_shown || at < 0)
        {
            return [];
        }

        var first = FirstShown(at);
        _first = _sessions[first].Ref;
        return [.. _sessions.Skip(first).Take(_columns)];
    }

    private static PhoneTone ToneOf(string state) => state switch
    {
        "running" => PhoneTone.Ok,
        "asking" => PhoneTone.Warning,
        _ => PhoneTone.Neutral,
    };
}

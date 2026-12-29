using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.LiveWall;

// What shows of the sessions: the pills and the panes.
internal sealed partial class PhoneWallViewModel
{
    // why: a new button for a pill would take a finger's tap and VoiceOver's place with it, so a pill lives as long as its session and only its words change
    private void Label(List<SessionRowView> wanted)
    {
        // lit: the panes on the screen, or the picked one while the tab is away
        bool Lit(SessionRowView s) => wanted.Count > 0
            ? wanted.Exists(w => string.Equals(w.Ref, s.Ref, StringComparison.Ordinal))
            : string.Equals(s.Ref, _selected, StringComparison.Ordinal);

        _pills.Follow([.. _sessions.Select(s => new WallPill(s.Ref, new PhoneCommand(() => Select(s.Ref))))], static p => p.Session);
        foreach (var (pill, session) in _pills.Zip(_sessions))
        {
            pill.Say(NameOf(session), Said(session.State), ToneOf(session.State), Lit(session));
        }
    }

    private void Sync()
    {
        var wanted = _kept ? KeptShown() : Wanted();
        Label(wanted);
        Drop(wanted);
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

            var target = new WallTarget(wanted[i].Provider, wanted[i].Id);
            var terminal = _open(target);
            _terminals.Insert(i, (wanted[i].Ref, terminal));
            Panes.Insert(i, PaneOf(terminal, target));
        }

        for (var i = 0; i < wanted.Count; i++)
        {
            Panes[i].Say(NameOf(wanted[i]), Said(wanted[i].State), ToneOf(wanted[i].State), Hears ? PaneAsk.Of(wanted[i]) : PaneAsk.None);
        }

        Mark();
    }

    private WallPane PaneOf(IWallTerminal terminal, WallTarget target)
    {
        var pane = new WallPane(terminal.View, terminal.TakeTools(), terminal.TakeKeys());
        if (_chat is { } chat && target.KeepsTalk)
        {
            pane.Chat = new PhoneCommand(() => chat(pane.Name, target));
        }

        return pane;
    }

    // takes the panes off that no longer show, and closes their terminals; a picture's was closed already
    private void Drop(List<SessionRowView> wanted)
    {
        for (var i = _terminals.Count - 1; i >= 0; i--)
        {
            if (!wanted.Exists(s => string.Equals(s.Ref, _terminals[i].Ref, StringComparison.Ordinal)))
            {
                if (!_kept)
                {
                    _terminals[i].Terminal.Dispose();
                }

                _terminals.RemoveAt(i);
                Panes.RemoveAt(i);
            }
        }
    }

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

    // the pictures that have room, the picked one among them; a closed pane is never opened again here
    private List<SessionRowView> KeptShown()
    {
        var kept = _sessions.FindAll(s => _terminals.Exists(t => string.Equals(t.Ref, s.Ref, StringComparison.Ordinal)));
        return kept.Count <= _columns ? kept : kept.FindAll(s => string.Equals(s.Ref, _selected, StringComparison.Ordinal));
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

    /// <inheritdoc />
    public void LinkLost()
    {
        _old = true;
        if (string.Equals(Message, NoSessions, StringComparison.Ordinal))
        {
            Message = Loading;
        }
    }

    /// <inheritdoc />
    public void LinkGaveUp()
    {
        if (string.Equals(Message, Loading, StringComparison.Ordinal) || string.Equals(Message, Labels.ReadingAgentList, StringComparison.Ordinal))
        {
            Message = PhoneLabels.WaitingForLink;
        }
    }

    private bool Hears => _shown && !_old;

    // no dot says "live" while the wall hears nothing
    private PhoneTone ToneOf(string state) => state switch
    {
        _ when !Hears => PhoneTone.Neutral,
        "running" => PhoneTone.Ok,
        "asking" => PhoneTone.Warning,
        _ => PhoneTone.Neutral,
    };

    // why: no word claims anything about a session nobody is hearing from
    private string Said(string state) => Hears ? WordOf(state) : string.Empty;

    private static string WordOf(string state) => state.Length == 0 ? state : string.Concat(char.ToUpperInvariant(state[0]).ToString(), state.AsSpan(1));

    // why: two agents without a title would both be called by their provider, so where each works is said too
    private static string NameOf(SessionRowView s)
    {
        if (s.Title is { Length: > 0 } title)
        {
            return title;
        }

        var where = UsageSessionStops.Where(s);
        return where.Length == 0 ? s.ProviderLabel : s.ProviderLabel + ", " + where;
    }
}

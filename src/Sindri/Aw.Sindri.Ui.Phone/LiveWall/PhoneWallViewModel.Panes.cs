using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.LiveWall;

// What shows of the sessions: the pills and the panes.
internal sealed partial class PhoneWallViewModel
{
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

    private static string WordOf(string state) => state.Length == 0 ? state : string.Concat(char.ToUpperInvariant(state[0]).ToString(), state.AsSpan(1));

    private static string NameOf(SessionRowView s) => s.Title is { Length: > 0 } title ? title : s.ProviderLabel;
}

using System.Collections.ObjectModel;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.ViewModels.Components;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>The warning of the New agent form (issue 6113): the live sessions already on the work the form names, before anything starts.</summary>
internal sealed class SimilarSessionsViewModel : ObservableObject
{
    private const int Shown = 3;

    private readonly HashSet<string> _said = new(StringComparer.Ordinal);
    private readonly List<StartedWork> _started = [];
    private IReadOnlyList<ComposedBoardView> _boards = [];
    private IReadOnlyList<SessionRowView> _live = [];
    private string _text = string.Empty;
    private string _repo = string.Empty;
    private string _finished = string.Empty;   // the text without the words still being typed
    private string _stable = string.Empty;   // the text at the last read

    /// <summary>The sessions to name, three at most; a row stays the same object while its session is named, so its button keeps focus.</summary>
    public ObservableCollection<SimilarSessionRow> Rows { get; } = [];

    /// <summary>"and 2 more"; empty when all are listed.</summary>
    public string MoreText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when the warning shows.</summary>
    public bool HasRows => Rows.Count > 0;

    /// <summary>True when more sessions match than are listed.</summary>
    public bool HasMore => MoreText.Length > 0;

#pragma warning disable CA1822, MA0041 // why: the view binds this as an instance property
    /// <summary>The warning's heading.</summary>
    public string Heading => Labels.NewAgentSimilarHeading;
#pragma warning restore CA1822, MA0041

    /// <summary>The live region that says a session once.</summary>
    public LiveAnnouncer Voice { get; } = new(Labels.NewAgentSimilarHeading);

    /// <summary>The row whose button has focus; the view sets it.</summary>
    internal SimilarSessionRow? Focused { get; set; }

    /// <summary>Raised when the row with focus is no longer shown.</summary>
    internal event EventHandler? FocusedRowEnded;

    /// <summary>Drops the list and what was said, so the next read starts over.</summary>
    internal void Forget()
    {
        _said.Clear();
        Voice.Quiet();
        Focused = null;
        (_boards, _live, _stable) = ([], [], _text);
        Draw();
    }

    /// <summary>Takes what a read says. What the read could not tell keeps what the last good one said.</summary>
    /// <param name="boards">The boards with their cards.</param>
    /// <param name="live">The live sessions.</param>
    /// <param name="failed">The boards whose read failed.</param>
    /// <param name="partial">True when the session list left some sources out.</param>
    /// <param name="ended">The sessions the list says have ended; only a partial read needs them.</param>
    internal void Take(IReadOnlyList<ComposedBoardView> boards, IReadOnlyList<SessionRowView> live, IReadOnlyList<string>? failed = null, bool partial = false,
        IReadOnlyList<EndedSessionView>? ended = null)
    {
        _boards = [.. boards, .. _boards.Where(b => failed?.Contains(b.Board.Id, StringComparer.Ordinal) == true)];
        foreach (var renamed in live.Where(fresh => _live.Any(old => _said.Contains(old.Ref) && IsSame(old, fresh))))
        {
            _ = _said.Add(renamed.Ref);   // the same session under its own id now: it was said already
        }

        _live = partial ? [.. live, .. _live.Where(old => !live.Any(fresh => IsSame(old, fresh)) && !HasEnded(old, live, ended))] : live;
        Draw();
        if (string.Equals(_text, _stable, StringComparison.Ordinal))
        {
            SayAll();   // nothing was typed since the last read: the words at the end are finished too
        }

        _stable = _text;
    }

    /// <summary>Takes what the form now says.</summary>
    /// <param name="text">The text that names the work.</param>
    /// <param name="repo">The chosen repo, or null.</param>
    /// <param name="finished">The text without the words still being typed; null when all of it is finished.</param>
    internal void Check(string text, string? repo, string? finished = null)
    {
        (_text, _repo, _finished) = (text, repo ?? string.Empty, finished ?? text);
        Draw();
    }

    /// <summary>Remembers a session the form started: the start route binds no ticket to it, so no board links it to its work.</summary>
    /// <param name="text">The text that names the work.</param>
    /// <param name="repo">The repo it was started in.</param>
    /// <param name="tmux">The name of the session's tmux session.</param>
    internal void Started(string text, string repo, string tmux)
    {
        var refs = TicketRefs.Find(text);
        if (refs.Count > 0)
        {
            _started.Add(new StartedWork(refs, repo, tmux));
        }
    }

    /// <summary>Says every row not said yet: the person has left the box they were typing in.</summary>
    internal void SayAll() => Say(Rows);

    // a session Sindri started is listed as its tmux session 'sindri-<act>' until the provider's own id is known
    private static bool IsSame(SessionRowView old, SessionRowView fresh) =>
        string.Equals(old.Ref, fresh.Ref, StringComparison.Ordinal)
        || (string.Equals(old.Provider, fresh.Provider, StringComparison.Ordinal)
            && (string.Equals(old.Id, fresh.Host.Session, StringComparison.Ordinal) || (old.LaunchId is { } launch && string.Equals(launch, fresh.LaunchId, StringComparison.Ordinal))));

    // A source that fails can last for days, so an ended session goes on the server's word. Not when its process is still listed under another id: a
    // Claude record that can't be opened lists the running session by its process, and its own id as ended
    private static bool HasEnded(SessionRowView old, IReadOnlyList<SessionRowView> live, IReadOnlyList<EndedSessionView>? ended) =>
        ended?.Any(e => string.Equals(e.Session.Ref, old.Ref, StringComparison.Ordinal)) == true
        && !live.Any(fresh => old.Pid is not null && fresh.Pid == old.Pid && string.Equals(fresh.Provider, old.Provider, StringComparison.Ordinal));

    // what the boards link to the work, and what the form itself started on it
    private IReadOnlyList<SimilarSessionRow> Find(string text)
    {
        var refs = TicketRefs.Find(text);
        return [.. SimilarSessions.Find(refs, _repo, _boards, _live)
            .Concat(SimilarSessions.FromHere(refs, _repo, _started, _live))
            .DistinctBy(r => r.Ref, StringComparer.Ordinal)];
    }

    private void Draw()
    {
        var found = Find(_text);
        MoreText = found.Count > Shown ? Labels.NewAgentSimilarMore(found.Count - Shown) : string.Empty;
        OnChanged(nameof(HasMore));
        var focused = Focused;
        var next = found.Take(Shown).ToList();
        if (focused is not null && found.Skip(Shown).FirstOrDefault(r => string.Equals(r.Ref, focused.Ref, StringComparison.Ordinal)) is { } later)
        {
            next[^1] = later;   // the focused session is still there: it is not pushed out by the three-row limit
        }

        var had = HasRows;
        Patch.To(Rows, [.. next.Select(Keep)], focused);
        if (had != HasRows)
        {
            OnChanged(nameof(HasRows));
        }

        var done = Find(_finished).Select(r => r.Ref).ToHashSet(StringComparer.Ordinal);
        Say(Rows.Where(r => done.Contains(r.Ref)));
        if (focused is not null && !Rows.Contains(focused))
        {
            Focused = null;
            FocusedRowEnded?.Invoke(this, EventArgs.Empty);
        }
    }

    // a session already shown keeps its row and takes the new words
    private SimilarSessionRow Keep(SimilarSessionRow fresh)
    {
        if (Rows.FirstOrDefault(r => string.Equals(r.Ref, fresh.Ref, StringComparison.Ordinal)) is not { } shown)
        {
            return fresh;
        }

        shown.Take(fresh);
        return shown;
    }

    private void Say(IEnumerable<SimilarSessionRow> rows)
    {
        var fresh = rows.Where(r => _said.Add(r.Ref)).Select(r => r.Spoken).ToList();
        if (fresh.Count > 0)
        {
            Voice.Say(Heading + ": " + string.Join(". ", fresh));
        }
    }
}

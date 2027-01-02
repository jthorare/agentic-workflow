using Aw.Kernel;
using Aw.Sindri.Contracts.Sessions;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>The card that shows: its replies, its links and its agent's terminal. Only that card is read, and only while somebody looks.</content>
internal sealed partial class BoardsViewModel
{
    internal static readonly TimeSpan Every = TimeSpan.FromSeconds(5);

    // Every card seen so far keeps its object, so a text typed on it is there when the card shows again.
    private readonly Dictionary<string, PhoneBoardCard> _known = new(StringComparer.Ordinal);
    private readonly BoardDoors _doors;
    private readonly TimeProvider _clock;
    private readonly CardTaps _taps;
    private readonly Dictionary<string, Uri?> _pages = new(StringComparer.Ordinal);
    private string? _askedPage;
    private int _watch;
    private bool _on;

    /// <summary>Gets the last read of the shown card, for a test to await.</summary>
    internal Task Reading { get; private set; } = Task.CompletedTask;

    /// <inheritdoc />
    public bool Follows(string type) => EventReach.Boards(type);

    /// <inheritdoc />
    public TimeSpan GoodFor => ReadPace.GoodFor;

    private PhoneBoardCard? Shown => !ShowsKanban && Panes.Beside is [PhoneBoardCard card] ? card : null;

    /// <inheritdoc />
    void IPhoneTab.Shown(bool on)
    {
        _watch++;
        _on = on;
        if (on)
        {
            _ = Watch(_watch);
        }
    }

    // Another card shows, or none.
    private void OnDrawn()
    {
        Gone = Shown is null ? Gone : GoneNow;
        _askedPage = null;
        Shown?.Link.Forget();
        Shown?.NoteLink.Forget();
        ReadShown();
    }

    private void ShowWaiting()
    {
        foreach (var card in _cards)
        {
            card.ShowWaiting(_doors.NeedsYou.Find(card.Facts.Run, card.Facts.Decisions));
        }
    }

    // why: an answer given on a card is refused by Needs You, whose own line about it nobody sees from here
    private void ShowRefused(string? why)
    {
        if (_on)
        {
            Refused.Text = why;
        }
    }

    private PhoneBoardCard CardOf(CardFacts facts)
    {
        if (!_known.TryGetValue(facts.Id, out var card))
        {
            _known[facts.Id] = card = new PhoneBoardCard(facts, facts.Stored is null ? null : new CardTalk(_api, _address, facts.Id, _clock), _taps);
        }

        return card;
    }

    private void OpenTerminal(PhoneBoardCard card)
    {
        if (card.Session is { } session)
        {
            _doors.Terminal(card.Title, session);
        }
    }

    // From a row, whose card wasn't read yet: its session is looked up first.
    private async Task OpenAgent(PhoneBoardCard card)
    {
        if (Kept is not null)
        {
            return;
        }

        Refused.Text = null;
        if (card.Session is null)
        {
            await FindSession(card).ConfigureAwait(true);
        }

        Refused.Text = card.Session is null ? CardLabels.NoAgent : null;
        OpenTerminal(card);
    }

    // why: what an agent says writes no ledger event, so the shown card is read on a clock until the tab leaves the screen
    private async Task Watch(int watch)
    {
        await Task.Delay(Every, _clock, CancellationToken.None).ConfigureAwait(true);
        while (watch == _watch)
        {
            if (Reading.IsCompleted)
            {
                ReadShown();
            }

            await Task.Delay(Every, _clock, CancellationToken.None).ConfigureAwait(true);
        }
    }

    // why: a kept board shows before there is a link, and a read that reached nothing would put an error on its card
    private void ReadShown() => Reading = Kept is null && Shown is { } card ? Read(card) : Task.CompletedTask;

    private Task Read(PhoneBoardCard card) => Task.WhenAll(ReadTalkThenSession(card), FindIssue(card));

    // why: the talk's read says which agent sits on the card, and the button opens that one
    private async Task ReadTalkThenSession(PhoneBoardCard card)
    {
        await (card.Talk?.Read() ?? Task.CompletedTask).ConfigureAwait(true);
        await FindSession(card).ConfigureAwait(true);
    }

    // The seat's agent, else the run's own session, is live as long as Sindri names it. Any other may have ended, so it counts only while Sindri lists it.
    // Only the newest look counts: an older one that answers late would bring an old session back.
    private async Task FindSession(PhoneBoardCard card)
    {
        var turn = card.NewLook();
        var named = card.Talk?.SeatSession ?? card.Facts.LiveSession;
        if (named is not null && CardRefs.Terminal(named) is { } live)
        {
            await ShowNamed(card, turn, named, live).ConfigureAwait(true);
            return;
        }

        card.ForgetNamed();
        if (card.Facts.Sessions.Count == 0)
        {
            card.ShowSession(session: null);
            return;
        }

        var listed = await _api.Sessions(_address(), new SessionQuery(), CancellationToken.None).ConfigureAwait(true);
        if (turn == card.Look && !listed.IsError)
        {
            var running = card.Facts.Sessions.FirstOrDefault(s => listed.Value.Sessions.Any(l => string.Equals(l.Ref, s, StringComparison.Ordinal)));
            card.ShowSession(CardRefs.Terminal(running));
        }
    }

    // why: a chat knows a session only by the name Sindri lists, which is not the launch's
    private async Task ShowNamed(PhoneBoardCard card, int turn, string named, WallTarget live)
    {
        // why: the session of another launch, a linked one too, must not stay on the button while this one is looked up
        if (!string.Equals(card.NamedBy, named, StringComparison.Ordinal))
        {
            card.ShowSession(session: null);
        }

        if (live.LaunchId is not { } launch || !live.KeepsTalk)
        {
            card.ShowSession(live, named);
            return;
        }

        var listed = await _api.Sessions(_address(), new SessionQuery(), CancellationToken.None).ConfigureAwait(true);
        // why: one read that fails says nothing new, so what was found stays
        if (turn == card.Look && !(listed.IsError && card.NamedBy is not null))
        {
            card.ShowSession((listed.IsError ? null : Own(listed.Value.Sessions, launch)) ?? live, named);
        }
    }

    // why: an agent that the launch's agent starts inherits the launch and its terminal, so the launch's own is the oldest one there. Its provider is not
    // asked: the seat names every launch as Claude Code's. A name made from the process goes away, so it is no name for a chat yet.
    private static WallTarget? Own(IReadOnlyList<SessionRowView> sessions, string launch)
    {
        var there = sessions.Where(s => string.Equals(s.LaunchId, launch, StringComparison.Ordinal) && string.Equals(s.Host.SocketKind, "sindri", StringComparison.Ordinal)
            && string.Equals(s.Host.Session, "snd-" + launch, StringComparison.Ordinal)).ToList();
        var own = there.Count == 1 || there.TrueForAll(static s => s.StartedAt is not null) ? there.MinBy(static s => s.StartedAt) : null;
        return own is { IdKnown: true } ? CardRefs.Terminal(own.Ref) : null;
    }

    private async Task FindIssue(PhoneBoardCard card)
    {
        if (card.Facts.Issue is not { } key || key.Contains('#', StringComparison.Ordinal))
        {
            return;
        }

        var page = _pages.TryGetValue(key, out var known) ? known : await AskPage(key).ConfigureAwait(true);
        if (page is not null && string.Equals(card.Facts.Issue, key, StringComparison.Ordinal))
        {
            card.ShowIssue(page);
        }
    }

    // Only Linear knows the address of its issue. A page that was found stays known. Any other is asked for again when the card is opened again.
    private async Task<Uri?> AskPage(string key)
    {
        if (string.Equals(_askedPage, key, StringComparison.Ordinal))
        {
            return null;
        }

        _askedPage = key;
        var issue = await _api.LinearIssue(_address(), key, CancellationToken.None).ConfigureAwait(true);
        if (issue.IsError && issue.Error.Kind != ErrorKind.NotFound)
        {
            _askedPage = CardTalk.IsLost(issue.Error) ? null : _askedPage;
            return null;
        }

        return _pages[key] = issue.IsError ? null : BoardText.HttpsLink(issue.Value.Url);
    }
}

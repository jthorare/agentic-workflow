using Aw.Kernel;
using Aw.Sindri.Ui.Api.Sessions;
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

    /// <summary>Gets the last read of the shown card, for a test to await.</summary>
    internal Task Reading { get; private set; } = Task.CompletedTask;

    private PhoneBoardCard? Shown => Panes.Beside is [PhoneBoardCard card] ? card : null;

    /// <inheritdoc />
    void IPhoneTab.Shown(bool on)
    {
        _watch++;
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
        ReadShown();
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

    private void ReadShown() => Reading = Shown is { } card ? Read(card) : Task.CompletedTask;

    private Task Read(PhoneBoardCard card) => Task.WhenAll(card.Talk?.Read() ?? Task.CompletedTask, FindSession(card), FindIssue(card));

    // The run's own session is live as long as the board names it. Any other may have ended, so it counts only while Sindri lists it.
    private async Task FindSession(PhoneBoardCard card)
    {
        if (CardRefs.Terminal(card.Facts.LiveSession) is { } live)
        {
            card.ShowSession(await Named(live).ConfigureAwait(true));
            return;
        }

        if (card.Facts.Sessions.Count == 0)
        {
            card.ShowSession(session: null);
            return;
        }

        var listed = await _api.Sessions(_address(), new SessionQuery(), CancellationToken.None).ConfigureAwait(true);
        if (!listed.IsError)
        {
            var running = card.Facts.Sessions.FirstOrDefault(s => listed.Value.Sessions.Any(l => string.Equals(l.Ref, s, StringComparison.Ordinal)));
            card.ShowSession(CardRefs.Terminal(running));
        }
    }

    // why: a chat knows a session only by the name Sindri lists, which is not the launch's
    private async Task<WallTarget> Named(WallTarget live)
    {
        if (live.LaunchId is not { } launch || !live.KeepsTalk)
        {
            return live;
        }

        var listed = await _api.Sessions(_address(), new SessionQuery(), CancellationToken.None).ConfigureAwait(true);
        var row = listed.IsError ? null : listed.Value.Sessions.FirstOrDefault(s => string.Equals(s.LaunchId, launch, StringComparison.Ordinal) && string.Equals(s.Provider, live.Provider, StringComparison.Ordinal));
        return CardRefs.Terminal(row?.Ref) ?? live;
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

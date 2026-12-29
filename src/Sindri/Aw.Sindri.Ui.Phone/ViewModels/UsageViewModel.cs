using System.Collections.ObjectModel;
using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Home;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// The Usage tab: how much each provider has left, and the agents out of usage: the sessions Sindri launched, from the session list, and the team lanes, from Home. It only reads.
/// What was read stays on the screen while the link is gone. Nothing is kept on disk.
/// </summary>
internal sealed class UsageViewModel : ObservableObject, IPhoneTab
{
    private const string Kind = "agent-limited";
    private const string Source = "home-lanes";
    private const string CantSee = "Sindri can't see which lanes are stopped on this computer";
    private const int MaxPages = 5;

    private readonly ISindriApi _api;
    private readonly Func<Uri> _address;
    private readonly Func<bool> _twentyFour;
    private readonly ObservableCollection<UsageProvider> _providers = [];
    private readonly ObservableCollection<UsageStopCard> _stops = [];
    private bool _read;
    private bool _noTeam;
    private UsageLimitsView? _limits;
    private IReadOnlyList<UsageStopCard> _sessions = [];
    private IReadOnlyList<UsageStopCard> _lanes = [];   // the lanes of the last read of Home that answered

    internal UsageViewModel(ISindriApi api, Func<Uri> address, TimeProvider clock, Func<bool>? twentyFour = null)
    {
        (_api, _address, Clock, _twentyFour) = (api, address, clock, twentyFour ?? (static () => false));
        Reload = new PhoneCommand(Load);
    }

    /// <summary>Gets the clock whose time zone the times are shown in.</summary>
    internal TimeProvider Clock { get; }

    /// <summary>Gets how much of each provider is left.</summary>
    public IReadOnlyList<UsageProvider> Providers => _providers;

    /// <summary>Gets a value indicating whether the cards say anything the line about an unseen computer doesn't.</summary>
    public bool ShowsProviders { get; private set => Set(ref field, value); }

    /// <summary>Gets the cards of who is out of usage.</summary>
    public IReadOnlyList<UsageStopCard> StopCards => _stops;

    /// <summary>Gets who is out of usage.</summary>
    internal IReadOnlyList<UsageStop> Stops => [.. _stops.Select(static c => c.Stop)];

    /// <summary>Gets a value indicating whether nothing was read yet and a read is under way.</summary>
    public bool IsLoading { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether Sindri was read and nobody is out.</summary>
    public bool IsEmpty { get; private set => Set(ref field, value); }

    /// <summary>Gets the line for a computer whose agent usage Sindri can't see, or null.</summary>
    public string? Unseen { get; private set => Set(ref field, value); }

    /// <summary>Gets what the unseen line means for this computer, or null.</summary>
    public string? UnseenNext { get; private set => Set(ref field, value); }

    /// <summary>Gets the line that says from when the rows are, or null when they are current.</summary>
    public string? Old { get; private set => Set(ref field, value); }

    /// <summary>Gets the line for a read that stopped before the last page of Home, or null.</summary>
    public string? Partial { get; private set => Set(ref field, value); }

    /// <summary>Gets Sindri's own words for the last call that failed, or null.</summary>
    public string? Problem { get; private set => Set(ref field, value); }

    /// <summary>Gets what reads again.</summary>
    public PhoneCommand Reload { get; }

    /// <summary>Gets the words of a page that has nothing to show yet.</summary>
    public string LoadingLine { get; private set => Set(ref field, value); } = PhoneLabels.LoadingPage;

    void IPhoneTab.LinkGaveUp() => LoadingLine = PhoneLabels.WaitingForLink;

    // why: "nobody is out" is a claim about now, and a lost link ends it until the next read
    void IPhoneTab.LinkLost() => IsEmpty = false;

    /// <summary>Reads who is out.</summary>
    /// <returns>The task.</returns>
    internal async Task Load()
    {
        (IsLoading, LoadingLine) = (!_read, PhoneLabels.LoadingPage);
        // why: none of the three needs another's answer, so over ssh they cost one round trip, not three
        var asked = _api.UsageLimits(_address(), CancellationToken.None);
        var listed = _api.Sessions(_address(), new SessionQuery(), CancellationToken.None);
        var first = _api.Home(_address(), after: null, CancellationToken.None);
        var limitsProblem = ReadLimits(await asked.ConfigureAwait(true));
        var sessionsProblem = ReadSessions(await listed.ConfigureAwait(true));
        ShowSessionsFirst();
        var stops = new List<UsageStopCard>();
        HomeSourceHealthView? lanes = null;
        string? after = null;
        for (var page = 0; page < MaxPages && (page == 0 || after is not null); page++)
        {
            var home = await (page == 0 ? first : _api.Home(_address(), after, CancellationToken.None)).ConfigureAwait(true);
            if (home.IsError)
            {
                (IsLoading, IsEmpty, Problem) = (false, false, home.Error.Message);
                ShowsProviders = true;
                ShowWithoutHome();
                return;
            }

            stops.AddRange(home.Value.NeedsYou.Concat(home.Value.Moving)
                .Where(static r => string.Equals(r.Kind, Kind, StringComparison.Ordinal))
                .Select(r => new UsageStopCard(r.Id, new(r.Title) { Detail = r.ResetsAt is { } at ? Time().Resets(at) : null })));
            lanes = home.Value.Sources?.FirstOrDefault(static s => string.Equals(s.Name, Source, StringComparison.Ordinal));
            after = home.Value.Cursor;
        }

        _read = true;
        Show(stops, lanes, partial: after is not null, limitsProblem ?? sessionsProblem, sessionsRead: sessionsProblem is null);
        ShowsProviders = Unseen is null || Providers.Any(static p => p.Unknown is null);
    }

    private PhoneTime Time() => PhoneTime.Of(Clock) with { TwentyFour = _twentyFour() };

    // why: the last figures stay on the screen through a failed read, with their age worked out again; a Sindri with no such route knows nothing, which is no error
    private string? ReadLimits(Result<UsageLimitsView> read)
    {
        if (read.IsError && !read.Error.IsNotFound())
        {
            Draw(_limits is null ? [] : UsageCards.From(_limits, Time()));
            return read.Error.Message;
        }

        _limits = read.IsError ? new([]) : read.Value;
        Draw(UsageCards.From(_limits, Time()));
        return null;
    }

    // why: a new card would take VoiceOver's place and a finger's touch with it, so a card lives as long as its provider and only its words change
    private void Draw(IReadOnlyList<UsageCard> cards)
    {
        _providers.Follow([.. cards.Select(static c => new UsageProvider(c.Name))], static p => p.Name);
        foreach (var (provider, card) in _providers.Zip(cards))
        {
            provider.Say(card);
        }
    }

    // why: as for the figures, what was read stays through a failed read, and a Sindri with no such list is no error
    private string? ReadSessions(Result<SessionList> read)
    {
        if (read.IsError && !read.Error.IsNotFound())
        {
            return read.Error.Message;
        }

        _sessions = read.IsError ? [] : UsageSessionStops.From(read.Value, _limits ?? new([]), Time());
        return null;
    }

    // why: Home can take five pages and a stopped session doesn't wait for them, so the lanes of the last read stay under it until then
    private void ShowSessionsFirst()
    {
        ShowStops([.. _sessions, .. _lanes]);
        if (_sessions.Count > 0)
        {
            IsEmpty = false;
            ShowsProviders = true;   // why: cards that came later, with Home, would push these rows down
            if (_noTeam)
            {
                (Unseen, UnseenNext) = (null, null);
            }
        }
    }

    // why: the lanes' rows come from one source; only a current read of it can say that nobody is out
    private void Show(List<UsageStopCard> stops, HomeSourceHealthView? lanes, bool partial, string? problem, bool sessionsRead)
    {
        _lanes = stops;
        ShowStops([.. _sessions, .. stops]);
        ShowLanes(lanes, stops.Count > 0);
        Partial = partial ? "Only the first five pages of Home were checked. More lanes may be out of usage." : null;
        (IsLoading, IsEmpty, Problem) = (false, Is(lanes, "ok") && !partial && sessionsRead && _stops.Count == 0, problem);
    }

    // why: what Home said before is no claim about now: no headline about teams stays, and the lanes kept from it are said to be old
    private void ShowWithoutHome()
    {
        (Unseen, UnseenNext) = (null, null);
        if (_lanes.Count > 0)
        {
            Old ??= "Home couldn't be read, so the lanes may be old.";
        }

        ShowStops([.. _sessions, .. _lanes]);
    }

    private void ShowStops(List<UsageStopCard> now)
    {
        var said = now.ConvertAll(static c => c.Stop);   // before Follow: a card that stays takes the new words
        _stops.Follow(now, static c => c.Key);
        foreach (var (card, stop) in _stops.Zip(said))
        {
            card.Stop = stop;
        }
    }

    private void ShowLanes(HomeSourceHealthView? lanes, bool any)
    {
        // why: Sindri keeps rows that it hasn't read anew, and no headline may say "none" or "can't see" over them
        var current = Is(lanes, "ok") || Is(lanes, "stale");
        var kept = !current && any;
        Old = kept ? Kept(lanes) : Is(lanes, "stale") ? Since(lanes?.LastGoodRead) : null;
        // why: with no team there are no lanes to miss, so no headline about them stands over a stopped session
        _noTeam = Is(lanes, "not-set-up");
        var listed = kept || (_noTeam && _sessions.Count > 0);
        (Unseen, UnseenNext) = listed ? (null, null) : Unseeable(lanes);
    }

    private static bool Is(HomeSourceHealthView? lanes, string state) => string.Equals(lanes?.State, state, StringComparison.Ordinal);

    // why: the state says which case it is, so no sentence of the server's is read. The words are about the list alone: the figures above it stand.
    private static (string? Unseen, string? Next) Unseeable(HomeSourceHealthView? lanes) => lanes?.State switch
    {
        "ok" or "stale" => (null, null),
        "not-set-up" => ("No agent team found", lanes.Reason is null
            ? "Stopped lanes come from an aw\u2011meta team, and Sindri found none on this computer."
            : "Stopped lanes come from an aw\u2011meta team. Sindri says: " + lanes.Reason),
        "unavailable" => (WithReason(CantSee, lanes.Reason), "Just after Sindri starts, this comes by itself. If it stays, the read failed, and aw\u2011meta status on the computer says more."),
        null => (CantSee, "The Sindri on it doesn't send this. Updating Sindri there may add it."),
        _ => (WithReason("No word on stopped lanes", lanes.Reason), "Sindri sent a state this app doesn't know. A newer app may say more."),
    };

    private static string Kept(HomeSourceHealthView? lanes) => lanes?.State switch
    {
        "not-set-up" => "Sindri found no agent team on this computer, so the lanes may be old.",
        "unavailable" => WithReason("Sindri has no fresh read of the lanes, so these may be old", lanes.Reason),
        _ => "Sindri doesn't say when the lanes were read, so they may be old.",
    };

    private static string WithReason(string words, string? reason) => reason is null ? words : words + ": " + reason;

    private string Since(DateTimeOffset? read) => read is { } at
        ? "Lanes not read lately. This is from " + Time().Past(at) + "."
        : "Lanes not read lately.";
}

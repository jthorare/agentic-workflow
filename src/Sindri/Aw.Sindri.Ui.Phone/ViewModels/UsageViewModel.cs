using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Home;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// The Usage tab: the agents out of usage, read from Home, and then how much each provider has left. It only reads, and a stopped agent opens from its row.
/// What was read stays on the screen while the link is gone. Nothing is kept on disk.
/// </summary>
internal sealed class UsageViewModel : ObservableObject, IPhoneTab
{
    private const string Kind = "agent-limited";
    private const string Source = "home-lanes";
    private const string CantSee = "Sindri can't see which agents are stopped on this computer";
    private const int MaxPages = 5;

    private readonly ISindriApi _api;
    private readonly Func<Uri> _address;
    private readonly Action<string, WallTarget> _open;
    private readonly Action _wall;
    private bool _read;
    private UsageLimitsView? _limits;

    /// <summary>The tab.</summary>
    /// <param name="api">Sindri.</param>
    /// <param name="address">Where it listens.</param>
    /// <param name="clock">The phone's clock.</param>
    /// <param name="open">Opens an agent's session, under a title.</param>
    /// <param name="wall">Opens the Wall, for a stopped agent with no session to open.</param>
    internal UsageViewModel(ISindriApi api, Func<Uri> address, TimeProvider clock, Action<string, WallTarget> open, Action wall)
    {
        (_api, _address, Clock, _open, _wall) = (api, address, clock, open, wall);
        Reload = new PhoneCommand(Load);
    }

    /// <summary>Gets the clock whose time zone the times are shown in.</summary>
    internal TimeProvider Clock { get; }

    /// <summary>Gets how much of each provider is left.</summary>
    public IReadOnlyList<UsageCard> Providers { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets a value indicating whether the cards say anything the line about an unseen computer doesn't.</summary>
    public bool ShowsProviders { get; private set => Set(ref field, value); }

    /// <summary>Gets who is out of usage.</summary>
    public IReadOnlyList<UsageStop> Stops { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets when everything here was last read, or null before that.</summary>
    public string? Updated { get; private set => Set(ref field, value); }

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

    /// <summary>Reads who is out.</summary>
    /// <returns>The task.</returns>
    internal async Task Load()
    {
        IsLoading = !_read;
        var listing = _api.Sessions(_address(), new SessionQuery(), CancellationToken.None);
        var limitsProblem = await ReadLimits(listing).ConfigureAwait(true);
        var sessions = await Live(listing).ConfigureAwait(true);
        var stops = new List<UsageStop>();
        HomeSourceHealthView? lanes = null;
        string? after = null;
        for (var page = 0; page < MaxPages && (page == 0 || after is not null); page++)
        {
            var home = await _api.Home(_address(), after, CancellationToken.None).ConfigureAwait(true);
            if (home.IsError)
            {
                (IsLoading, IsEmpty, Problem) = (false, false, home.Error.Message);
                ShowsProviders = true;
                return;
            }

            stops.AddRange(home.Value.NeedsYou.Concat(home.Value.Moving)
                .Where(static r => string.Equals(r.Kind, Kind, StringComparison.Ordinal))
                .Select(r => UsageStops.From(r, sessions, PhoneTime.Of(Clock), _open, _wall)));
            lanes = home.Value.Sources?.FirstOrDefault(static s => string.Equals(s.Name, Source, StringComparison.Ordinal));
            after = home.Value.Cursor;
        }

        _read = true;
        Show(stops, lanes, partial: after is not null);
        Problem = limitsProblem;
        ShowsProviders = Unseen is null || Providers.Any(static p => p.Unknown is null || p.Sessions is not null);
        if (limitsProblem is null)
        {
            Updated = "Updated " + PhoneTime.Of(Clock).Past(Clock.GetUtcNow());
        }
    }

    // why: without the sessions the rows and the figures still stand, so a failed read of them is no problem to tell
    private static async Task<SessionList?> Live(Task<Result<SessionList>> listing) => await listing.ConfigureAwait(true) is { IsError: false } read ? read.Value : null;

    // why: the last figures stay on the screen through a failed read, with their age worked out again; a Sindri with no such route knows nothing, which is no error
    private async Task<string?> ReadLimits(Task<Result<SessionList>> listing)
    {
        var read = await _api.UsageLimits(_address(), CancellationToken.None).ConfigureAwait(true);
        var sessions = await Live(listing).ConfigureAwait(true);
        if (read.IsError && !read.Error.IsNotFound())
        {
            Providers = _limits is null ? [] : UsageCards.From(_limits, sessions, Clock);
            return read.Error.Message;
        }

        _limits = read.IsError ? new([]) : read.Value;
        Providers = UsageCards.From(_limits, sessions, Clock);
        return null;
    }

    // why: the rows come from one source; only a current read of it can say that nobody is out
    private void Show(List<UsageStop> stops, HomeSourceHealthView? lanes, bool partial)
    {
        Stops = stops;
        // why: Sindri keeps rows that it hasn't read anew, and no headline may say "none" or "can't see" over them
        var current = Is(lanes, "ok") || Is(lanes, "stale");
        var kept = !current && stops.Count > 0;
        Old = kept ? Kept(lanes) : Is(lanes, "stale") ? Since(lanes?.LastGoodRead) : null;
        (Unseen, UnseenNext) = kept ? (null, null) : Unseeable(lanes);
        Partial = partial ? "Only the first five pages of Home were checked. More agents may be out of usage." : null;
        (IsLoading, IsEmpty, Problem) = (false, Is(lanes, "ok") && !partial && stops.Count == 0, null);
    }

    private static bool Is(HomeSourceHealthView? lanes, string state) => string.Equals(lanes?.State, state, StringComparison.Ordinal);

    // why: the state says which case it is, so no sentence of the server's is read. The words are about the list alone: the figures above it stand.
    private static (string? Unseen, string? Next) Unseeable(HomeSourceHealthView? lanes) => lanes?.State switch
    {
        "ok" or "stale" => (null, null),
        "not-set-up" => ("No agent team found", lanes.Reason is null
            ? "The list of stopped agents comes from an aw\u2011meta team, and Sindri found none on this computer."
            : "The list of stopped agents comes from an aw\u2011meta team. Sindri says: " + lanes.Reason),
        "unavailable" => (WithReason(CantSee, lanes.Reason), "Just after Sindri starts, this comes by itself. If it stays, the read failed, and aw\u2011meta status on the computer says more."),
        null => (CantSee, "The Sindri on it doesn't send this. Updating Sindri there may add it."),
        _ => (WithReason("No word on stopped agents", lanes.Reason), "Sindri sent a state this app doesn't know. A newer app may say more."),
    };

    private static string Kept(HomeSourceHealthView? lanes) => lanes?.State switch
    {
        "not-set-up" => "Sindri found no agent team on this computer, so these may be old.",
        "unavailable" => WithReason("Sindri has no fresh read of the agents, so these may be old", lanes.Reason),
        _ => "Sindri doesn't say when these were read, so they may be old.",
    };

    private static string WithReason(string words, string? reason) => reason is null ? words : words + ": " + reason;

    private string Since(DateTimeOffset? read) => read is { } at
        ? "Not read lately. This is from " + PhoneTime.Of(Clock).Past(at) + "."
        : "Not read lately.";
}
